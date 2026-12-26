using LuxOs.Panel.Configuration;
using LuxOs.Panel.Operations;
using LuxOs.Panel.Player;
using LuxOs.Panel.RemoteAccess;
using LuxOs.Panel.Setup;
using LuxOs.Panel.Storage;
using Microsoft.Extensions.Options;

namespace LuxOs.Panel.Backup;

/// <summary>
/// The restore of a backup in the first setup: the backups found at a destination, a ZFS archive imported first, then
/// the data of the chosen backup put in place, on a version of Lux OS the same as the one that made it or newer. The
/// configuration comes back as it was, the first setup still to complete, and LuxPlayer, when the backup has it, runs
/// </summary>
public sealed class BackupRestore
{
    #region Fields

    /// <summary>
    /// The destinations of the backups
    /// </summary>
    private readonly IBackupStorage _storage;

    /// <summary>
    /// The archives of the host
    /// </summary>
    private readonly IArchiveHost _archives;

    /// <summary>
    /// The configuration of the appliance
    /// </summary>
    private readonly ApplianceStore _store;

    /// <summary>
    /// The backups, whose settings come back
    /// </summary>
    private readonly BackupService _backups;

    /// <summary>
    /// The remote access, whose settings come back
    /// </summary>
    private readonly RemoteAccessService _remote;

    /// <summary>
    /// LuxPlayer, whose installation comes back
    /// </summary>
    private readonly LuxPlayerInstaller _player;

    /// <summary>
    /// The LuxDSP server of LuxPlayer, which comes back
    /// </summary>
    private readonly LuxPlayerServer _server;

    /// <summary>
    /// The units of the host
    /// </summary>
    private readonly IUnitManager _units;

    /// <summary>
    /// The settings of the panel
    /// </summary>
    private readonly PanelOptions _options;

    #endregion

    #region Constructor

    /// <summary>
    /// Creates the restore
    /// </summary>
    /// <param name="storage">The destinations of the backups</param>
    /// <param name="archives">The archives of the host</param>
    /// <param name="store">The configuration of the appliance</param>
    /// <param name="backups">The backups</param>
    /// <param name="remote">The remote access</param>
    /// <param name="player">LuxPlayer</param>
    /// <param name="server">The LuxDSP server of LuxPlayer</param>
    /// <param name="units">The units of the host</param>
    /// <param name="options">The settings of the panel</param>
    public BackupRestore(
        IBackupStorage storage,
        IArchiveHost archives,
        ApplianceStore store,
        BackupService backups,
        RemoteAccessService remote,
        LuxPlayerInstaller player,
        LuxPlayerServer server,
        IUnitManager units,
        IOptions<PanelOptions> options)
    {
        this._storage = storage;
        this._archives = archives;
        this._store = store;
        this._backups = backups;
        this._remote = remote;
        this._player = player;
        this._server = server;
        this._units = units;
        this._options = options.Value;
    }

    #endregion

    #region Public methods

    /// <summary>
    /// The ZFS archives that can hold backups: those imported and those on the disks to import
    /// </summary>
    /// <param name="cancellation">Cancels the search</param>
    /// <returns>Their names</returns>
    public async Task<IReadOnlyList<string>> ArchivesAsync(CancellationToken cancellation) =>
    [
        .. (await this._archives.ArchivesAsync(cancellation)).Select(archive => archive.Name),
        .. await this._archives.ImportableAsync(cancellation),
    ];

    /// <summary>
    /// The backups at a destination, after the import of its archive when it is a ZFS archive not yet imported
    /// </summary>
    /// <param name="destination">The destination</param>
    /// <param name="cancellation">Cancels the search</param>
    /// <returns>The backups, the newest first</returns>
    public async Task<IReadOnlyList<BackupFile>> FindAsync(BackupDestination destination, CancellationToken cancellation)
    {
        if (destination.Kind == BackupDestinationKind.Archive && (await this._archives.ImportableAsync(cancellation)).Contains(destination.ArchiveName))
            await this._archives.ImportAsync(destination.ArchiveName!, cancellation);
        await using IBackupFolder folder = await this._storage.OpenAsync(destination, cancellation);
        return await folder.ListAsync(cancellation);
    }

    /// <summary>
    /// Puts the data of a backup in place, once its manifest shows a version of Lux OS this one restores; the
    /// configuration, the backups and the remote access read their settings again, the graphics card is left to be
    /// detected again on this hardware, and the first setup stays to complete; LuxPlayer back in its folder starts
    /// </summary>
    /// <param name="destination">The destination</param>
    /// <param name="file">The backup</param>
    /// <param name="cancellation">Cancels the restore</param>
    /// <returns>The manifest of the backup</returns>
    /// <exception cref="BackupTooNewException">The backup comes from a newer version of Lux OS</exception>
    public async Task<BackupManifest> RestoreAsync(BackupDestination destination, BackupFile file, CancellationToken cancellation)
    {
        await using IBackupFolder folder = await this._storage.OpenAsync(destination, cancellation);
        BackupManifest manifest;
        await using (Stream input = folder.OpenRead(file.FileName))
            manifest = await BackupArchive.ReadManifestAsync(input, cancellation);
        if (!manifest.RestoresOn(ServiceBoard.PanelVersion))
            throw new BackupTooNewException(manifest.Version);

        // A backup without an address leaves the one of a restore before it in place
        this._server.Clear();
        await using (Stream input = folder.OpenRead(file.FileName))
            await BackupArchive.ExtractAsync(input, this._options.DataRoot, cancellation);

        await this._store.ReloadAsync(settings => settings with { SetupComplete = false, Graphics = null });
        this._backups.Resume(manifest.Created);
        this._remote.Reload();
        // The unit found no player when the system started, and starts only when asked
        if (await this._player.InstalledVersionAsync(cancellation) is not null)
            await this._units.RestartAsync(this._options.LuxPlayerUnit);
        return manifest;
    }

    #endregion
}

/// <summary>
/// A backup comes from a newer version of Lux OS than the one that restores it
/// </summary>
/// <param name="version">The version that made it</param>
public sealed class BackupTooNewException(string version) : Exception($"the backup comes from Lux OS {version}")
{
    #region Properties

    /// <summary>
    /// The version that made the backup
    /// </summary>
    public string Version { get; } = version;

    #endregion
}
