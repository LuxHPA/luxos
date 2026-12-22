using System.Globalization;
using LuxOs.Panel.Configuration;
using LuxOs.Panel.HostSystem;
using LuxOs.Panel.Storage;
using Microsoft.Extensions.Options;

namespace LuxOs.Panel.Backup;

/// <summary>
/// The destinations of the backups on the host, mounted one at a time in a folder of the host for as long as they are
/// open: a share with the newest SMB dialect it answers or with NFS, a USB disk by the identifier of its filesystem, a
/// dataset of a ZFS archive created on first use and mounted only then
/// </summary>
public sealed class HostBackupStorage : IBackupStorage
{
    #region Constants

    /// <summary>
    /// The folder of the host where a destination is mounted
    /// </summary>
    private const string MountPoint = "/run/lux/backup";

    #endregion

    #region Static fields

    /// <summary>
    /// The SMB dialects tried, the newest first
    /// </summary>
    private static readonly string[] s_smbVersions = ["3.1.1", "3.0", "2.1", "2.0"];

    #endregion

    #region Fields

    /// <summary>
    /// The programs of the host
    /// </summary>
    private readonly HostShell _shell;

    /// <summary>
    /// The settings of the panel
    /// </summary>
    private readonly PanelOptions _options;

    /// <summary>
    /// Lets one destination be open at a time
    /// </summary>
    private readonly SemaphoreSlim _open = new SemaphoreSlim(1, 1);

    #endregion

    #region Constructor

    /// <summary>
    /// Creates the destinations
    /// </summary>
    /// <param name="shell">The programs of the host</param>
    /// <param name="options">The settings of the panel</param>
    public HostBackupStorage(HostShell shell, IOptions<PanelOptions> options)
    {
        this._shell = shell;
        this._options = options.Value;
    }

    #endregion

    #region Public methods

    /// <inheritdoc />
    public async Task<IBackupFolder> OpenAsync(BackupDestination destination, CancellationToken cancellation)
    {
        await this._open.WaitAsync(cancellation);
        try
        {
            await this._shell.RunAsync("mkdir", ["-p", MountPoint], null, cancellation);
            string folder = MountPoint;
            switch (destination.Kind)
            {
                case BackupDestinationKind.Share:
                    await this.MountShareAsync(destination.Share, cancellation);
                    folder = Path.Combine(MountPoint, BackupDestination.Folder);
                    break;
                case BackupDestinationKind.Usb:
                    await this._shell.RunAsync("mount", [$"/dev/disk/by-uuid/{destination.VolumeUuid}", MountPoint], null, cancellation);
                    folder = Path.Combine(MountPoint, BackupDestination.Folder);
                    break;
                case BackupDestinationKind.Archive:
                    string dataset = $"{destination.ArchiveName}/{BackupDestination.Folder}";
                    await this._shell.RunAsync("sh", ["-c", "zfs list -H -o name \"$1\" >/dev/null 2>&1 || zfs create -o mountpoint=legacy \"$1\"", "sh", dataset], null, cancellation);
                    await this._shell.RunAsync("mount", ["-t", "zfs", dataset, MountPoint], null, cancellation);
                    break;
            }
            await this._shell.RunAsync("mkdir", ["-p", folder], null, cancellation);
            return new HostFolder(this, folder);
        }
        catch
        {
            await this.UnmountAsync();
            throw;
        }
    }

    #endregion

    #region Private methods

    /// <summary>
    /// Mounts a share, read and write, with the newest SMB dialect it answers or with NFS
    /// </summary>
    /// <param name="share">The share</param>
    /// <param name="cancellation">Cancels the mount</param>
    /// <returns>A task that completes when the share is mounted</returns>
    private async Task MountShareAsync(NetworkShare share, CancellationToken cancellation)
    {
        if (share.Protocol == ShareProtocol.Nfs)
        {
            await this._shell.RunAsync("mount", ["-t", "nfs", "-o", "soft,timeo=100,retrans=2", $"{share.Server}:/{share.Path.TrimStart('/')}", MountPoint], null, cancellation);
            return;
        }

        string? credentials = null;
        if (share.Credentials is not null)
        {
            credentials = Path.Combine(this._options.DataRoot, "panel", "credentials", "backup");
            await this._shell.WriteFileAsync(credentials, $"username={share.Credentials.User}\npassword={share.Credentials.Password}\n", "0600", cancellation);
        }
        try
        {
            HostCommandException? last = null;
            foreach (string version in s_smbVersions)
            {
                try
                {
                    string options = $"vers={version},{(credentials is null ? "guest" : $"credentials={credentials}")},iocharset=utf8,file_mode=0600,dir_mode=0700";
                    await this._shell.RunAsync("mount", ["-t", "cifs", "-o", options, $"//{share.Server}/{share.Path.Trim('/')}", MountPoint], null, cancellation);
                    return;
                }
                catch (HostCommandException failure)
                {
                    last = failure;
                }
            }
            throw last!;
        }
        finally
        {
            if (credentials is not null)
                await this._shell.RunAsync("rm", ["-f", credentials], null, CancellationToken.None);
        }
    }

    /// <summary>
    /// Unmounts the destination, if mounted, and lets another be open
    /// </summary>
    /// <returns>A task that completes when the folder is free</returns>
    private async Task UnmountAsync()
    {
        try
        {
            await this._shell.RunAsync("sh", ["-c", "! mountpoint -q \"$1\" || umount \"$1\"", "sh", MountPoint], null, CancellationToken.None);
        }
        finally
        {
            this._open.Release();
        }
    }

    #endregion

    #region Nested types

    /// <summary>
    /// The folder of the backups of the mounted destination, read and written through the programs of the host
    /// </summary>
    /// <param name="storage">The destinations</param>
    /// <param name="folder">The folder on the host</param>
    private sealed class HostFolder(HostBackupStorage storage, string folder) : IBackupFolder
    {
        /// <inheritdoc />
        public async Task<IReadOnlyList<BackupFile>> ListAsync(CancellationToken cancellation)
        {
            string listing = await storage._shell.RunAsync("find", [folder, "-maxdepth", "1", "-type", "f", "-name", "lux-backup-*.tar.zst", "-printf", "%f\\t%s\\n"], null, cancellation);
            return listing.Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .Select(line => line.Split('\t'))
                .Select(parts => BackupFile.Parse(parts[0], long.Parse(parts[1], CultureInfo.InvariantCulture)))
                .OfType<BackupFile>()
                .OrderByDescending(file => file.Created)
                .ToList();
        }

        /// <inheritdoc />
        public Stream OpenRead(string fileName) => storage._shell.OpenRead(Path.Combine(folder, fileName));

        /// <inheritdoc />
        public Stream OpenWrite(string fileName) => storage._shell.OpenWrite(Path.Combine(folder, fileName));

        /// <inheritdoc />
        public Task RenameAsync(string fileName, string newName, CancellationToken cancellation) =>
            storage._shell.RunAsync("mv", ["-f", Path.Combine(folder, fileName), Path.Combine(folder, newName)], null, cancellation);

        /// <inheritdoc />
        public Task DeleteAsync(string fileName, CancellationToken cancellation) =>
            storage._shell.RunAsync("rm", ["-f", Path.Combine(folder, fileName)], null, cancellation);

        /// <inheritdoc />
        public async ValueTask DisposeAsync() => await storage.UnmountAsync();
    }

    #endregion
}
