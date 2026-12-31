using System.Globalization;
using LuxOs.Panel.HostSystem;
using LuxOs.Panel.Storage;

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

    #region Fields

    /// <summary>
    /// The programs of the host
    /// </summary>
    private readonly HostShell _shell;

    /// <summary>
    /// The shares mounted for a moment
    /// </summary>
    private readonly HostShares _shares;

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
    /// <param name="shares">The shares mounted for a moment</param>
    public HostBackupStorage(HostShell shell, HostShares shares)
    {
        this._shell = shell;
        this._shares = shares;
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
                    await this._shares.MountAsync(
                        destination.Share, MountPoint, true, "backup", Timeout.InfiniteTimeSpan, cancellation);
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
            try
            {
                await this._shell.RunAsync("mkdir", ["-p", folder], null, cancellation);
            }
            catch (HostCommandException refused)
            {
                throw new DestinationNotWritableException(refused);
            }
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
