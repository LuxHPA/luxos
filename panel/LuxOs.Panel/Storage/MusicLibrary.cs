using LuxOs.Panel.Configuration;
using LuxOs.Panel.Setup;
using Microsoft.Extensions.Options;

namespace LuxOs.Panel.Storage;

/// <summary>
/// The sources of the music of the appliance and its share on the home network: each source is put in place on the
/// host and kept in the configuration of the appliance, which lists it, removes it and finds it again after a restore
/// </summary>
public sealed class MusicLibrary
{
    #region Constants

    /// <summary>
    /// The folder of the music that holds the one of the system disk
    /// </summary>
    private const string SystemFolderName = "system-disk";

    #endregion

    #region Fields

    /// <summary>
    /// The music storage of the host
    /// </summary>
    private readonly IMusicStorage _storage;

    /// <summary>
    /// The archives of the host
    /// </summary>
    private readonly IArchiveHost _archives;

    /// <summary>
    /// The configuration of the appliance
    /// </summary>
    private readonly ApplianceStore _store;

    /// <summary>
    /// The settings of the panel
    /// </summary>
    private readonly PanelOptions _options;

    #endregion

    #region Constructor

    /// <summary>
    /// Creates the library
    /// </summary>
    /// <param name="storage">The music storage of the host</param>
    /// <param name="archives">The archives of the host</param>
    /// <param name="store">The configuration of the appliance</param>
    /// <param name="options">The settings of the panel</param>
    public MusicLibrary(IMusicStorage storage, IArchiveHost archives, ApplianceStore store, IOptions<PanelOptions> options)
    {
        this._storage = storage;
        this._archives = archives;
        this._store = store;
        this._options = options.Value;
    }

    #endregion

    #region Public methods

    /// <summary>
    /// Takes the music folder of the system disk among the sources, mounted on itself as the other sources are mounted
    /// </summary>
    /// <returns>A task that completes when the source is mounted and kept</returns>
    public async Task UseSystemFolderAsync()
    {
        await this._storage.MountAsync(MusicMount.ForSystemFolder(this.SystemFolder), null, CancellationToken.None);
        await this.KeepAsync(new MusicLocation(MusicLocationKind.SystemFolder, MusicLocationKind.SystemFolder.ToString(), this.SystemFolder));
    }

    /// <summary>
    /// Mounts a filesystem used as it is, in a folder named after its label
    /// </summary>
    /// <param name="volume">The filesystem</param>
    /// <param name="cancellation">Cancels the mount</param>
    /// <returns>A task that completes when the filesystem is mounted and kept</returns>
    public async Task AddVolumeAsync(Volume volume, CancellationToken cancellation)
    {
        string where = Path.Combine(this._options.MusicPath, MusicMount.FolderName(volume.Label, $"disk-{volume.Uuid[..Math.Min(8, volume.Uuid.Length)]}"));
        await this._storage.MountAsync(MusicMount.ForVolume(volume, where), null, cancellation);
        await this.KeepAsync(new MusicLocation(MusicLocationKind.Volume, volume.Uuid, where, volume.Label));
    }

    /// <summary>
    /// Mounts a network share that answered its test, with the dialect it answered for SMB
    /// </summary>
    /// <param name="share">The share</param>
    /// <param name="smbVersion">The SMB dialect the server answered, for SMB</param>
    /// <param name="cancellation">Cancels the mount</param>
    /// <returns>A task that completes when the share is mounted and kept</returns>
    public async Task AddShareAsync(NetworkShare share, string? smbVersion, CancellationToken cancellation)
    {
        MusicLocation location = new MusicLocation(
            MusicLocationKind.Share,
            share.Address,
            Path.Combine(this._options.MusicPath, MusicMount.FolderName($"{share.Server}-{share.Path}", "share")),
            null,
            share.Protocol,
            share.Server,
            share.Path,
            share.Credentials?.User,
            smbVersion);
        await this._storage.MountAsync(this.ShareMount(location), share.Credentials, cancellation);
        await this.KeepAsync(location);
    }

    /// <summary>
    /// Mounts a share again at a new address or with new credentials, in the same folder, so the media server keeps its
    /// library
    /// </summary>
    /// <param name="location">The share as it is kept</param>
    /// <param name="share">The share that answered its test</param>
    /// <param name="smbVersion">The SMB dialect the server answered, for SMB</param>
    /// <param name="cancellation">Cancels the mount</param>
    /// <returns>A task that completes when the share is mounted again and kept</returns>
    public async Task ChangeShareAsync(MusicLocation location, NetworkShare share, string? smbVersion, CancellationToken cancellation)
    {
        MusicLocation changed = location with
        {
            Key = share.Address,
            Server = share.Server,
            SharePath = share.Path,
            User = share.Credentials?.User,
            SmbVersion = smbVersion,
        };
        await this._storage.MountAsync(this.ShareMount(changed), share.Credentials, cancellation);
        await this._store.UpdateAsync(settings => settings with
        {
            Music = (settings.Music ?? []).Select(kept => kept == location ? changed : kept).ToList(),
        });
    }

    /// <summary>
    /// Creates a ZFS archive on some disks, erasing them, mounted in a folder of the music named after it
    /// </summary>
    /// <param name="name">The name of the archive</param>
    /// <param name="mode">How the music spreads over the disks</param>
    /// <param name="disks">The disks</param>
    /// <param name="cancellation">Cancels the creation</param>
    /// <returns>A task that completes when the archive is mounted and kept</returns>
    public async Task CreateArchiveAsync(string name, ArchiveMode mode, IReadOnlyList<Disk> disks, CancellationToken cancellation)
    {
        await this._storage.CreateArchiveAsync(name, mode, disks, cancellation);
        await this.KeepAsync(new MusicLocation(MusicLocationKind.Archive, name, Path.Combine(this._options.MusicPath, name)));
    }

    /// <summary>
    /// Takes an archive found on the disks as it is: imports it, mounted in the folder of the music under its name
    /// </summary>
    /// <param name="name">The archive</param>
    /// <param name="cancellation">Cancels the import</param>
    /// <returns>A task that completes when the archive is mounted and kept</returns>
    public async Task ImportArchiveAsync(string name, CancellationToken cancellation)
    {
        await this._archives.ImportAsync(name, cancellation);
        await this.KeepAsync(new MusicLocation(MusicLocationKind.Archive, name, Path.Combine(this._options.MusicPath, name)));
    }

    /// <summary>
    /// Removes a source: a filesystem or a share is unmounted for good, an archive is exported with its music on its
    /// disks, the folder of the system disk stays with its music and takes no more
    /// </summary>
    /// <param name="location">The source</param>
    /// <param name="cancellation">Cancels the removal</param>
    /// <returns>A task that completes when the source is gone</returns>
    public async Task RemoveAsync(MusicLocation location, CancellationToken cancellation)
    {
        switch (location.Kind)
        {
            case MusicLocationKind.Volume or MusicLocationKind.Share or MusicLocationKind.SystemFolder:
                await this._storage.UnmountAsync(location.Unit, cancellation);
                break;
            case MusicLocationKind.Archive:
                await this._archives.ExportAsync(location.Key, cancellation);
                break;
        }
        await this._store.UpdateAsync(settings => settings with { Music = (settings.Music ?? []).Where(kept => kept != location).ToList() });
    }

    /// <summary>
    /// Shares the local music on the home network with a user and a password, or changes them
    /// </summary>
    /// <param name="credentials">The user and the password</param>
    /// <param name="cancellation">Cancels the configuration</param>
    /// <returns>A task that completes when the share is served</returns>
    public async Task ShareAsync(ShareCredentials credentials, CancellationToken cancellation)
    {
        await this._storage.ShareMusicAsync(credentials, cancellation);
        await this._store.UpdateAsync(settings => settings with { MusicShareUser = credentials.User });
    }

    /// <summary>
    /// Shares the local music again for the user of a restored configuration, whose password Samba keeps
    /// </summary>
    /// <param name="user">The user</param>
    /// <param name="cancellation">Cancels the configuration</param>
    /// <returns>A task that completes when the share is served</returns>
    public Task ResumeSharingAsync(string user, CancellationToken cancellation) => this._storage.ResumeSharingAsync(user, cancellation);

    /// <summary>
    /// Stops sharing the local music
    /// </summary>
    /// <param name="cancellation">Cancels the request</param>
    /// <returns>A task that completes when the share is no longer served</returns>
    public async Task StopSharingAsync(CancellationToken cancellation)
    {
        await this._storage.StopSharingAsync(cancellation);
        await this._store.UpdateAsync(settings => settings with { MusicShareUser = null });
    }

    /// <summary>
    /// Puts a source kept by a restored configuration back in place on this host: an archive imported by its name, a
    /// filesystem mounted when a disk has it, a share mounted again with its kept credentials, which tests it
    /// </summary>
    /// <param name="location">The source</param>
    /// <param name="volumes">The filesystems of the disks of the host</param>
    /// <param name="importable">The archives the host can import</param>
    /// <param name="cancellation">Cancels the work</param>
    /// <returns>Whether the source is in place</returns>
    public async Task<bool> ReattachAsync(MusicLocation location, IReadOnlyList<Volume> volumes, IReadOnlyList<string> importable, CancellationToken cancellation)
    {
        switch (location.Kind)
        {
            case MusicLocationKind.Archive:
                if ((await this._archives.ArchivesAsync(cancellation)).Any(archive => archive.Name == location.Key))
                    return true;
                if (!importable.Contains(location.Key))
                    return false;
                await this._archives.ImportAsync(location.Key, cancellation);
                return true;
            case MusicLocationKind.Volume:
                if (volumes.FirstOrDefault(volume => volume.Uuid == location.Key) is not Volume found)
                    return false;
                await this._storage.MountAsync(MusicMount.ForVolume(found, location.Where), null, cancellation);
                return true;
            case MusicLocationKind.Share:
                await this._storage.MountAsync(this.ShareMount(location), null, cancellation);
                return true;
            default:
                return true;
        }
    }

    #endregion

    #region Private methods

    /// <summary>
    /// The mount of a share, with the credentials file of its unit for an SMB share with a user
    /// </summary>
    /// <param name="location">The share</param>
    /// <returns>The mount</returns>
    private MusicMount ShareMount(MusicLocation location) => location.Protocol == ShareProtocol.Smb
        ? MusicMount.ForSmb(location.Server!, location.SharePath!, location.SmbVersion ?? string.Empty, location.User is null ? null : this.CredentialsFile(location.Unit), location.Where)
        : MusicMount.ForNfs(location.Server!, location.SharePath!, location.Where);

    /// <summary>
    /// Keeps a source in the configuration, in place of one with the same key
    /// </summary>
    /// <param name="location">The source</param>
    /// <returns>A task that completes when the configuration is written</returns>
    private Task KeepAsync(MusicLocation location) => this._store.UpdateAsync(settings => settings with
    {
        Music = [.. (settings.Music ?? []).Where(kept => kept.Kind != location.Kind || kept.Key != location.Key), location],
    });

    /// <summary>
    /// The file of the credentials of a mount
    /// </summary>
    /// <param name="unit">The mount unit</param>
    /// <returns>The path on the host</returns>
    private string CredentialsFile(string unit) => Path.Combine(this._options.DataRoot, "panel", "credentials", unit);

    #endregion

    #region Properties

    /// <summary>
    /// The sources, in the order they were added
    /// </summary>
    public IReadOnlyList<MusicLocation> Locations => this._store.Current.Music ?? [];

    /// <summary>
    /// The folder of the source of the system disk
    /// </summary>
    private string SystemFolder => Path.Combine(this._options.MusicPath, SystemFolderName);

    /// <summary>
    /// The user of the share of the local music, none when the music is not shared
    /// </summary>
    public string? ShareUser => this._store.Current.MusicShareUser;

    #endregion
}
