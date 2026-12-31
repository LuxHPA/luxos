using LuxOs.Panel.Backup;
using LuxOs.Panel.Catalog;
using LuxOs.Panel.Configuration;
using LuxOs.Panel.Containers;
using LuxOs.Panel.Graphics;
using LuxOs.Panel.HostSystem;
using LuxOs.Panel.Operations;
using LuxOs.Panel.RemoteAccess;
using LuxOs.Panel.Sound;
using LuxOs.Panel.Storage;
using LuxOs.Panel.SystemImage;
using VulkanReport = LuxHPA.Api.VulkanReport;

namespace LuxOs.Panel.Setup;

/// <summary>
/// The first setup of the appliance, one for the whole panel: the step shown and the answers outlive the pages, so a
/// page that comes back, as after a change of the address of the appliance, finds the setup where it was. The name and
/// the network apply at their step; the rest applies at the end, task by task, and a failed task runs again from itself.
/// The configuration is a new one, with the services, their music and the cards they use, or one restored from a backup
/// </summary>
public sealed class SetupWizard
{
    #region Fields

    /// <summary>
    /// The configuration of the appliance
    /// </summary>
    private readonly ApplianceStore _store;

    /// <summary>
    /// The name and time zone of the host
    /// </summary>
    private readonly IHostIdentity _identity;

    /// <summary>
    /// The time zone of the appliance
    /// </summary>
    private readonly ApplianceTimeZone _timeZone;

    /// <summary>
    /// The machine of the appliance
    /// </summary>
    private readonly HostPlatform _platform;

    /// <summary>
    /// The catalog of the services
    /// </summary>
    private readonly ServiceCatalog _catalog;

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

    /// <summary>
    /// The sound card of the board
    /// </summary>
    private readonly SoundCards _soundCards;

    /// <summary>
    /// Lux OS, which restarts the host
    /// </summary>
    private readonly SystemUpdate _system;

    /// <summary>
    /// The graphics cards of the host, or <see langword="null"/> until they are read
    /// </summary>
    private IReadOnlyList<GraphicsCard>? _cards;

    /// <summary>
    /// The tasks done before the user went back from a failed task, by key and subject: a new plan does not run them again
    /// </summary>
    private HashSet<(string Key, string? Subject)> _done = [];

    #endregion

    #region Constructor

    /// <summary>
    /// Creates the setup
    /// </summary>
    /// <param name="store">The configuration of the appliance</param>
    /// <param name="identity">The name and time zone of the host</param>
    /// <param name="timeZone">The time zone of the appliance</param>
    /// <param name="platform">The machine of the appliance</param>
    /// <param name="catalog">The catalog of the services</param>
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
    /// <param name="soundCards">The sound card of the board</param>
    /// <param name="system">Lux OS, which restarts the host</param>
    public SetupWizard(
        ApplianceStore store,
        IHostIdentity identity,
        ApplianceTimeZone timeZone,
        HostPlatform platform,
        ServiceCatalog catalog,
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
        SoundCards soundCards,
        SystemUpdate system)
    {
        this._store = store;
        this._identity = identity;
        this._timeZone = timeZone;
        this._platform = platform;
        this._catalog = catalog;
        this.Answers = new SetupAnswers(catalog);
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
        this._soundCards = soundCards;
        this._system = system;
        // After a restart of the panel the setup goes on with the name the appliance already took
        this.Answers.HostName = store.Current.HostName;
        this.Answers.Name = store.Current.Name;
    }

    #endregion

    #region Public methods

    /// <summary>
    /// Opens the next step
    /// </summary>
    public void Next()
    {
        this.Step = this.Steps[this.Steps.IndexOf(this.Step) + 1];
        this.Notify();
    }

    /// <summary>
    /// Opens the previous step; leaving the summary after a failed task drops the tasks, keeping in mind those done
    /// </summary>
    public void Back()
    {
        if (this.Tasks is not null && this.Finishing is not { IsCompleted: false })
        {
            this._done = this.Tasks.Where(task => task.State == SetupTaskState.Done).Select(task => (task.Key, task.Subject)).ToHashSet();
            this.Tasks = null;
        }
        this.Step = this.Steps[this.Steps.IndexOf(this.Step) - 1];
        this.Notify();
    }

    /// <summary>
    /// Gives the host the name typed and opens the next step
    /// </summary>
    /// <param name="hostName">The host name of the name typed</param>
    /// <returns>A task that completes when the host has the name</returns>
    public async Task ApplyNameAsync(string hostName)
    {
        await this._identity.SetHostNameAsync(hostName, CancellationToken.None);
        await this._store.UpdateAsync(settings => settings with { Name = this.Answers.Name, HostName = hostName });
        this.Answers.HostName = hostName;
        this.Next();
    }

    /// <summary>
    /// Applies the answers task by task, from the first task not yet done, and completes the setup; the tasks go on when
    /// the page that started them closes
    /// </summary>
    /// <param name="timeZone">The time zone of the browser</param>
    /// <returns>A task that completes when the setup is complete or a task failed</returns>
    public Task FinishAsync(string timeZone)
    {
        if (this.Tasks is null)
        {
            this.Tasks = this.PlanTasks(timeZone);
            foreach (SetupTask task in this.Tasks.Where(task => this._done.Contains((task.Key, task.Subject))))
                task.State = SetupTaskState.Done;
        }
        this.Finishing = Task.Run(this.RunTasksAsync);
        return this.Finishing;
    }

    /// <summary>
    /// Restores a backup and takes its configuration as the answers: its services this host can run, and the
    /// sources of music this host has, a missing one asking a media server for the music again; the graphics card and the
    /// sound card are detected again and the network stays as it is
    /// </summary>
    /// <param name="destination">Where the backup is</param>
    /// <param name="file">The backup</param>
    /// <returns>A task that completes when the configuration is restored</returns>
    public async Task RestoreAsync(BackupDestination destination, BackupFile file)
    {
        BackupManifest manifest = await this._restore.RestoreAsync(destination, file, CancellationToken.None);
        ApplianceSettings restored = this._store.Current;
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
        this.Answers.Services.Clear();
        this.Answers.Services.UnionWith(restored.Services ?? []);
        this.Answers.Services.IntersectWith(this._catalog.Entries.Select(entry => entry.Id));
        this.Answers.UnavailableServices = (restored.Services ?? []).Except(this.Answers.Services).ToList();
        this.Answers.MusicMissing = this.Answers.MediaServer is not null && (found.Count == 0 || found.Count < restored.Music!.Count);
        if (restored.HostName is string hostName)
            this.Answers.HostName = hostName;
        await this._store.UpdateAsync(settings => settings with { Music = found, Services = [.. this.Answers.Services] });
        this.Next();
    }

    /// <summary>
    /// Reads the graphics cards of the host, once: they decide whether the setup asks for the one of LuxDSP
    /// </summary>
    /// <returns>A task that completes when the cards are known</returns>
    public async Task ReadGraphicsAsync()
    {
        this._cards ??= await this._graphics.CardsAsync(CancellationToken.None);
        this.Notify();
    }

    /// <summary>
    /// Gives LuxDSP the graphics card chosen, or none, installing LuxDSP or creating its container again, and reads what
    /// its Vulkan check found
    /// </summary>
    /// <returns>A task that completes when the outcome is among the answers</returns>
    public async Task CheckGraphicsAsync()
    {
        string? slot = this.Answers.GraphicsSlot;
        await this.AssignGraphicsAsync(slot);
        await this._board.RefreshAsync(CancellationToken.None);
        if (this._board[ServiceId.LuxDsp].Installed)
            await this._operations.ReconfigureAsync(ServiceId.LuxDsp);
        else
            await this._operations.InstallAsync(ServiceId.LuxDsp, false);

        VulkanReport report = await this._luxDsp.VulkanAsync(CancellationToken.None);
        this.Answers.GraphicsCheck = (slot, report);
        this.Notify();
    }

    #endregion

    #region Private methods

    /// <summary>
    /// The tasks that apply the answers, in order; the restart of the host, which a new sound card needs, is the last
    /// </summary>
    /// <param name="timeZone">The time zone of the browser</param>
    /// <returns>The tasks</returns>
    private List<SetupTask> PlanTasks(string timeZone)
    {
        SetupAnswers answers = this.Answers;
        List<SetupStep> steps = this.Steps;
        bool restored = answers.Restored is not null;
        List<SetupTask> tasks = [];
        if (restored)
            tasks.Add(new SetupTask("hostName", answers.HostName, () => this._identity.SetHostNameAsync(answers.HostName!, CancellationToken.None)));
        tasks.Add(new SetupTask("timeZone", timeZone, () => this._timeZone.SetAsync(timeZone, CancellationToken.None)));

        if (restored)
            tasks.AddRange(this.RestoredMusicTasks());
        if (steps.Contains(SetupStep.Music))
            tasks.AddRange(this.MusicTasks());
        if (steps.Contains(SetupStep.Graphics))
        {
            tasks.Add(new SetupTask("graphics", null, async () =>
            {
                await this.AssignGraphicsAsync(answers.GraphicsSlot);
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
        if (restored && answers.MediaServer?.Id == ServiceId.Lms)
            tasks.Add(new SetupTask("libraryScan", answers.MediaServer.Name, () => this._lms.RebuildLibraryAsync(CancellationToken.None)));
        // A restored LuxDSP keeps the source it had
        if (answers.MediaServer is CatalogEntry mediaServer && answers.Services.Contains(ServiceId.LuxDsp) && !restored)
        {
            string key = mediaServer.ProposedSource is null ? "luxDspSource" : "luxDspProposal";
            tasks.Add(new SetupTask(key, mediaServer.Id.ToString(), async () =>
                await this._luxDsp.UseSourceAsync(mediaServer, CancellationToken.None)));
        }
        if (restored && this._remote.Settings is { Enabled: true } remote)
            tasks.Add(new SetupTask("remoteAccess", remote.Domain, () => this._remote.EnableAsync(remote, CancellationToken.None)));
        bool soundCard = steps.Contains(SetupStep.SoundCard);
        if (soundCard && answers.SoundCard is SoundChoice choice)
            tasks.Add(new SetupTask("soundCard", choice.Card?.Title ?? choice.Lines, () => this._soundCards.SetAsync(choice, CancellationToken.None)));
        tasks.Add(new SetupTask("complete", null, () => this._store.UpdateAsync(settings => settings with { SetupComplete = true })));
        if (soundCard && answers.SoundCard != answers.SoundCardAtStart)
            tasks.Add(new SetupTask(SetupTask.Restart, null, this._system.RebootAsync));
        return tasks;
    }

    /// <summary>
    /// Runs the tasks not yet done, in order, and stops at the first that fails
    /// </summary>
    /// <returns>A task that completes when every task is done or one failed</returns>
    private async Task RunTasksAsync()
    {
        foreach (SetupTask task in this.Tasks!.Where(task => task.State != SetupTaskState.Done))
        {
            task.State = SetupTaskState.Running;
            task.Error = null;
            this.Notify();
            try
            {
                await task.Run();
                task.State = SetupTaskState.Done;
            }
            catch (Exception error)
            {
                task.State = SetupTaskState.Failed;
                task.Error = error.Message;
                this.Notify();
                return;
            }
            this.Notify();
        }
    }

    /// <summary>
    /// Gives LuxDSP a graphics card, or none, in the configuration of the appliance
    /// </summary>
    /// <param name="slot">The PCI address of the card, or <see langword="null"/> for the processor</param>
    /// <returns>A task that completes when the configuration is written</returns>
    private async Task AssignGraphicsAsync(string? slot)
    {
        GraphicsCard? card = this.GraphicsCards.FirstOrDefault(card => card.Slot == slot);
        GraphicsAssignment? assignment = card is null
            ? null
            : GraphicsAssignment.For(card, this.GraphicsCards, card.Nvidia ? null : await this._graphics.RenderGroupAsync(card, CancellationToken.None));
        await this._store.UpdateAsync(settings => settings with { Graphics = assignment });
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
        if (this._store.Current.MusicShareUser is string user && !this.Answers.ExportMusic)
            yield return new SetupTask("resumeShare", user, () => this._library.ResumeSharingAsync(user, CancellationToken.None));
    }

    /// <summary>
    /// Tells the pages that the setup changed
    /// </summary>
    private void Notify() => this.Changed?.Invoke();

    #endregion

    #region Properties

    /// <summary>
    /// The steps the answers lead through, in order: a restored configuration has its services, and asks for the music
    /// this host lacks and for the cards of this host; the graphics card is asked for where LuxDSP can use one
    /// </summary>
    public List<SetupStep> Steps =>
    [
        SetupStep.Name,
        SetupStep.Network,
        SetupStep.Start,
        .. this.Answers.Restored is null ? [SetupStep.Services] : Array.Empty<SetupStep>(),
        .. (this.Answers.Restored is null ? this.Answers.MediaServer is not null : this.Answers.MusicMissing) ? [SetupStep.Music] : Array.Empty<SetupStep>(),
        .. this.Answers.Services.Contains(ServiceId.LuxDsp) && this.GraphicsCards.Any(card => card.Supported) ? [SetupStep.Graphics] : Array.Empty<SetupStep>(),
        .. this.Answers.Services.Contains(ServiceId.LuxPlayer) && this._platform.BoardSoundCard ? [SetupStep.SoundCard] : Array.Empty<SetupStep>(),
        SetupStep.Summary,
    ];

    /// <summary>
    /// The graphics cards of the host, none before they are read
    /// </summary>
    public IReadOnlyList<GraphicsCard> GraphicsCards => this._cards ?? [];

    /// <summary>
    /// The step shown
    /// </summary>
    public SetupStep Step { get; private set; } = SetupStep.Name;

    /// <summary>
    /// The answers so far
    /// </summary>
    public SetupAnswers Answers { get; }

    /// <summary>
    /// The tasks of the end of the setup, once started
    /// </summary>
    public IReadOnlyList<SetupTask>? Tasks { get; private set; }

    /// <summary>
    /// The run of the tasks, once started
    /// </summary>
    public Task? Finishing { get; private set; }

    #endregion

    #region Events

    /// <summary>
    /// Raised when the step, the answers applied or the tasks change
    /// </summary>
    public event Action? Changed;

    #endregion
}

/// <summary>
/// A step of the first setup
/// </summary>
public enum SetupStep
{
    /// <summary>
    /// The name of the appliance
    /// </summary>
    Name,

    /// <summary>
    /// The network
    /// </summary>
    Network,

    /// <summary>
    /// A new configuration or one restored from a backup
    /// </summary>
    Start,

    /// <summary>
    /// The services to install
    /// </summary>
    Services,

    /// <summary>
    /// Where the music comes from
    /// </summary>
    Music,

    /// <summary>
    /// The graphics card of LuxDSP
    /// </summary>
    Graphics,

    /// <summary>
    /// The sound card of the board
    /// </summary>
    SoundCard,

    /// <summary>
    /// The summary, which applies the rest
    /// </summary>
    Summary,
}

/// <summary>
/// A task of the end of the first setup
/// </summary>
/// <param name="key">Its key among the texts</param>
/// <param name="subject">What it acts on, shown with it</param>
/// <param name="run">The work</param>
public sealed class SetupTask(string key, string? subject, Func<Task> run)
{
    #region Constants

    /// <summary>
    /// The key of the task that restarts the host, the last one of a setup that needs it
    /// </summary>
    public const string Restart = "restart";

    #endregion

    #region Properties

    /// <summary>
    /// The key of the task among the texts
    /// </summary>
    public string Key { get; } = key;

    /// <summary>
    /// What the task acts on
    /// </summary>
    public string? Subject { get; } = subject;

    /// <summary>
    /// The work
    /// </summary>
    public Func<Task> Run { get; } = run;

    /// <summary>
    /// Where the task is
    /// </summary>
    public SetupTaskState State { get; set; }

    /// <summary>
    /// Why the task failed
    /// </summary>
    public string? Error { get; set; }

    #endregion
}

/// <summary>
/// Where a task of the end of the setup is
/// </summary>
public enum SetupTaskState
{
    /// <summary>
    /// Not started
    /// </summary>
    Pending,

    /// <summary>
    /// Running
    /// </summary>
    Running,

    /// <summary>
    /// Done
    /// </summary>
    Done,

    /// <summary>
    /// Failed
    /// </summary>
    Failed,
}
