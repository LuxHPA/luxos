using LuxHPA.Api;
using LuxOs.Panel.Backup;
using LuxOs.Panel.Catalog;
using LuxOs.Panel.Configuration;
using LuxOs.Panel.Containers;
using LuxOs.Panel.Graphics;
using LuxOs.Panel.HostSystem;
using LuxOs.Panel.Operations;
using LuxOs.Panel.RemoteAccess;
using LuxOs.Panel.Storage;

namespace LuxOs.Panel.Setup;

/// <summary>
/// The setup of an appliance with LuxDSP and the media servers: a new configuration, with the services, their music and
/// the graphics card of LuxDSP, or one restored from a backup
/// </summary>
public sealed class FullSetup : SetupWizard
{
    #region Fields

    /// <summary>
    /// The sources of the music
    /// </summary>
    private readonly MusicLibrary _library;

    /// <summary>
    /// The graphics cards of the host
    /// </summary>
    private readonly IGraphicsCards _graphics;

    /// <summary>
    /// The disks of the host
    /// </summary>
    private readonly IDiskInventory _disks;

    /// <summary>
    /// The operations on the services
    /// </summary>
    private readonly ServiceOperations _operations;

    /// <summary>
    /// The state of the services
    /// </summary>
    private readonly ServiceBoard _board;

    /// <summary>
    /// The API of LuxDSP
    /// </summary>
    private readonly LuxDspClient _luxDsp;

    /// <summary>
    /// The commands of LMS
    /// </summary>
    private readonly LmsClient _lms;

    /// <summary>
    /// The restore of backups
    /// </summary>
    private readonly BackupRestore _restore;

    /// <summary>
    /// The archives of the host
    /// </summary>
    private readonly IArchiveHost _archives;

    /// <summary>
    /// The remote access
    /// </summary>
    private readonly RemoteAccessService _remote;

    #endregion

    #region Constructor

    /// <summary>
    /// Creates the setup
    /// </summary>
    /// <param name="store">The configuration of the appliance</param>
    /// <param name="identity">The name and time zone of the host</param>
    /// <param name="library">The sources of the music</param>
    /// <param name="graphics">The graphics cards of the host</param>
    /// <param name="disks">The disks of the host</param>
    /// <param name="operations">The operations on the services</param>
    /// <param name="board">The state of the services</param>
    /// <param name="luxDsp">The API of LuxDSP</param>
    /// <param name="lms">The commands of LMS</param>
    /// <param name="restore">The restore of backups</param>
    /// <param name="archives">The archives of the host</param>
    /// <param name="remote">The remote access</param>
    /// <param name="timeZone">The time zone of the appliance</param>
    public FullSetup(
        ApplianceStore store,
        IHostIdentity identity,
        MusicLibrary library,
        IGraphicsCards graphics,
        IDiskInventory disks,
        ServiceOperations operations,
        ServiceBoard board,
        LuxDspClient luxDsp,
        LmsClient lms,
        BackupRestore restore,
        IArchiveHost archives,
        RemoteAccessService remote,
        ApplianceTimeZone timeZone)
        : base(store, identity, timeZone)
    {
        this._library = library;
        this._graphics = graphics;
        this._disks = disks;
        this._operations = operations;
        this._board = board;
        this._luxDsp = luxDsp;
        this._lms = lms;
        this._restore = restore;
        this._archives = archives;
        this._remote = remote;
    }

    #endregion

    #region Public methods

    /// <summary>
    /// Restores a backup and takes its configuration as the answers: its services; the sources of music
    /// this host has are kept, and a missing one asks for the music again; the graphics card is detected again and the
    /// network stays as it is
    /// </summary>
    /// <param name="destination">Where the backup is</param>
    /// <param name="file">The backup</param>
    /// <returns>A task that completes when the configuration is restored</returns>
    public async Task RestoreAsync(BackupDestination destination, BackupFile file)
    {
        BackupManifest manifest = await this._restore.RestoreAsync(destination, file, CancellationToken.None);
        ApplianceSettings restored = this.Store.Current;
        IReadOnlyList<Volume> volumes = (await this._disks.DisksAsync(CancellationToken.None)).SelectMany(disk => disk.Volumes).ToList();
        IReadOnlyList<string> archives = await this._restore.ArchivesAsync(CancellationToken.None);
        List<MusicLocation> found = (restored.Music ?? []).Where(location => location.Kind switch
        {
            MusicLocationKind.Archive => archives.Contains(location.Key),
            MusicLocationKind.Volume => volumes.Any(volume => volume.Uuid == location.Key),
            _ => true,
        }).ToList();

        this.Answers.Restored = manifest;
        this.Answers.RestoredMusic = found;
        this.Answers.MusicMissing = found.Count < (restored.Music?.Count ?? 0) || (restored.Music?.Count ?? 0) == 0;
        this.Answers.Services.Clear();
        this.Answers.Services.UnionWith(restored.Services ?? []);
        if (restored.HostName is string hostName)
            this.Answers.HostName = hostName;
        await this.Store.UpdateAsync(settings => settings with { Music = found });
        this.Next();
    }

    /// <summary>
    /// Gives LuxDSP a graphics card, or none, installing LuxDSP or creating its container again, and reads what its
    /// Vulkan check found
    /// </summary>
    /// <param name="card">The card, or <see langword="null"/> for the processor</param>
    /// <param name="cards">All the cards of the host</param>
    /// <returns>The outcome of the check</returns>
    public async Task<VulkanReport> CheckGraphicsAsync(GraphicsCard? card, IReadOnlyList<GraphicsCard> cards)
    {
        await this.AssignGraphicsAsync(card, cards);
        await this._board.RefreshAsync(CancellationToken.None);
        if (this._board[ServiceId.LuxDsp].Installed)
            await this._operations.ReconfigureAsync(ServiceId.LuxDsp);
        else
            await this._operations.InstallAsync(ServiceId.LuxDsp, false);

        VulkanReport report = await this._luxDsp.VulkanAsync(CancellationToken.None);
        this.Answers.GraphicsCheck = (card?.Slot, report);
        this.Notify();
        return report;
    }

    #endregion

    #region Protected methods

    /// <inheritdoc />
    protected override List<SetupTask> PlanTasks(string timeZone)
    {
        SetupAnswers answers = this.Answers;
        bool restored = answers.Restored is not null;
        List<SetupTask> tasks = [];
        if (restored)
            tasks.Add(new SetupTask("hostName", answers.HostName, () => this.Identity.SetHostNameAsync(answers.HostName!, CancellationToken.None)));
        tasks.Add(this.TimeZoneTask(timeZone));

        if (answers.MediaServer is not null)
        {
            if (restored)
                tasks.AddRange(this.RestoredMusicTasks());
            if (!restored || answers.MusicMissing)
                tasks.AddRange(this.MusicTasks());
        }
        if (answers.Services.Contains(ServiceId.LuxDsp))
        {
            tasks.Add(new SetupTask("graphics", null, async () =>
            {
                IReadOnlyList<GraphicsCard> cards = await this._graphics.CardsAsync(CancellationToken.None);
                await this.AssignGraphicsAsync(cards.FirstOrDefault(card => card.Slot == answers.GraphicsSlot), cards);
                await this._board.RefreshAsync(CancellationToken.None);
                if (this._board[ServiceId.LuxDsp].Installed && answers.GraphicsCheck?.Slot != answers.GraphicsSlot)
                    await this._operations.ReconfigureAsync(ServiceId.LuxDsp);
            }));
        }
        foreach (ServiceId service in answers.Services)
        {
            tasks.Add(new SetupTask("install", service.ToString(), async () =>
            {
                await this._board.RefreshAsync(CancellationToken.None);
                if (!this._board[service].Installed)
                    await this._operations.InstallAsync(service, false);
            }));
        }
        // A restored LMS has its settings and playlists, and builds its library again from the music
        if (restored && answers.MediaServer == ServiceId.Lms)
            tasks.Add(new SetupTask("libraryScan", "LMS", () => this._lms.RebuildLibraryAsync(CancellationToken.None)));
        // A restored LuxDSP keeps the source it had
        if (answers.MediaServer is ServiceId mediaServer && answers.Services.Contains(ServiceId.LuxDsp) && !restored)
        {
            tasks.Add(new SetupTask("luxDspSource", mediaServer.ToString(), async () =>
                await this._luxDsp.UseLocalSourceAsync(mediaServer, CancellationToken.None)));
        }
        if (restored && this._remote.Settings is { Enabled: true } remote)
            tasks.Add(new SetupTask("remoteAccess", remote.Domain, () => this._remote.EnableAsync(remote, CancellationToken.None)));
        tasks.Add(this.CompleteTask());
        return tasks;
    }

    #endregion

    #region Private methods

    /// <summary>
    /// Gives LuxDSP a graphics card, or none, in the configuration of the appliance
    /// </summary>
    /// <param name="card">The card, or <see langword="null"/> for the processor</param>
    /// <param name="cards">All the cards of the host</param>
    /// <returns>A task that completes when the configuration is written</returns>
    private async Task AssignGraphicsAsync(GraphicsCard? card, IReadOnlyList<GraphicsCard> cards)
    {
        GraphicsAssignment? assignment = card is null
            ? null
            : GraphicsAssignment.For(card, cards, card.Nvidia ? null : await this._graphics.RenderGroupAsync(card, CancellationToken.None));
        await this.Store.UpdateAsync(settings => settings with { Graphics = assignment });
    }

    /// <summary>
    /// The tasks that put the music in place
    /// </summary>
    /// <returns>The tasks</returns>
    private IEnumerable<SetupTask> MusicTasks()
    {
        SetupAnswers answers = this.Answers;
        if (answers.MusicSource == MusicSource.Network)
        {
            NetworkShare share = answers.Share;
            yield return new SetupTask("mountShare", share.Address, () => this._library.AddShareAsync(share, answers.ShareTest?.Test.Version, CancellationToken.None));
            yield break;
        }

        if (answers.KeepDisks)
        {
            if (answers.SystemDiskMusic)
                yield return new SetupTask("systemFolder", null, this._library.UseSystemFolderAsync);
            foreach ((string uuid, string name) in answers.Volumes)
            {
                yield return new SetupTask("mountVolume", name, async () =>
                {
                    Volume volume = (await this._disks.DisksAsync(CancellationToken.None)).SelectMany(disk => disk.Volumes).Single(volume => volume.Uuid == uuid);
                    await this._library.AddVolumeAsync(volume, CancellationToken.None);
                });
            }
            foreach (string name in answers.Archives)
                yield return new SetupTask("importArchive", name, () => this._library.ImportArchiveAsync(name, CancellationToken.None));
        }
        else
        {
            yield return new SetupTask("createArchive", answers.ArchiveName, async () =>
            {
                IReadOnlyList<Disk> disks = DiskChoice.Taken(await this._disks.DisksAsync(CancellationToken.None), answers.ArchiveDisks);
                await this._library.CreateArchiveAsync(answers.ArchiveName, answers.ArchiveMode!, disks, CancellationToken.None);
            });
        }

        if (answers.ExportMusic)
        {
            ShareCredentials credentials = new ShareCredentials(answers.ExportUser!, answers.ExportPassword!);
            yield return new SetupTask("shareMusic", credentials.User, () => this._library.ShareAsync(credentials, CancellationToken.None));
        }
    }

    /// <summary>
    /// The tasks that put back in place the sources of music of a restored configuration this host has, and its share of
    /// the music
    /// </summary>
    /// <returns>The tasks</returns>
    private IEnumerable<SetupTask> RestoredMusicTasks()
    {
        if (this.Answers.RestoredMusic.Any(location => location.Kind == MusicLocationKind.SystemFolder))
            yield return new SetupTask("systemFolder", null, this._library.UseSystemFolderAsync);
        foreach (MusicLocation location in this.Answers.RestoredMusic.Where(location => location.Kind != MusicLocationKind.SystemFolder))
        {
            yield return new SetupTask("reattach", location.Label ?? location.Key, async () =>
            {
                IReadOnlyList<Volume> volumes = (await this._disks.DisksAsync(CancellationToken.None)).SelectMany(disk => disk.Volumes).ToList();
                IReadOnlyList<string> importable = await this._archives.ImportableAsync(CancellationToken.None);
                if (!await this._library.ReattachAsync(location, volumes, importable, CancellationToken.None))
                    throw new InvalidOperationException($"{location.Label ?? location.Key} is not on this appliance");
            });
        }
        if (this.Store.Current.MusicShareUser is string user && !this.Answers.ExportMusic)
            yield return new SetupTask("resumeShare", user, () => this._library.ResumeSharingAsync(user, CancellationToken.None));
    }

    #endregion

    #region Properties

    /// <inheritdoc />
    public override List<SetupStep> Steps =>
    [
        SetupStep.Name,
        SetupStep.Network,
        SetupStep.Start,
        .. this.Answers.Restored is null
            ? [SetupStep.Services, .. this.Answers.MediaServer is not null ? [SetupStep.Music] : Array.Empty<SetupStep>()]
            : this.Answers.MediaServer is not null && this.Answers.MusicMissing ? [SetupStep.Music] : Array.Empty<SetupStep>(),
        .. this.Answers.Services.Contains(ServiceId.LuxDsp) ? [SetupStep.Graphics] : Array.Empty<SetupStep>(),
        SetupStep.Summary,
    ];

    /// <inheritdoc />
    public override bool InstallsServices => true;

    #endregion
}
