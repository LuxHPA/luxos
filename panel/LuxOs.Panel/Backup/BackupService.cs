using LuxHPA.Web.Hosting;
using LuxOs.Panel.Alerts;
using LuxOs.Panel.Catalog;
using LuxOs.Panel.Configuration;
using LuxOs.Panel.Containers;
using LuxOs.Panel.HostSystem;
using LuxOs.Panel.Operations;
using LuxOs.Panel.Player;
using LuxOs.Panel.Setup;
using Microsoft.Extensions.Options;

namespace LuxOs.Panel.Backup;

/// <summary>
/// The backups of the appliance: on the schedule and on demand, to the destination chosen, with the services that write
/// their data stopped for the time of the copy and started again after; the oldest backups of the appliance beyond the
/// number kept are deleted. The outcome is shown in the panel, a failure among the alerts. The settings, the password of
/// a share included, are a file of the data readable by root only
/// </summary>
public sealed class BackupService : BackgroundService
{
    #region Fields

    /// <summary>
    /// The destinations of the backups
    /// </summary>
    private readonly IBackupStorage _storage;

    /// <summary>
    /// The Docker Engine of the host
    /// </summary>
    private readonly DockerHost _docker;

    /// <summary>
    /// The operations on the services, none of which runs next to a backup
    /// </summary>
    private readonly ServiceOperations _operations;

    /// <summary>
    /// The catalog, with the services that write their data
    /// </summary>
    private readonly ServiceCatalog _catalog;

    /// <summary>
    /// What a backup leaves out
    /// </summary>
    private readonly BackupSelection _selection;

    /// <summary>
    /// The service manager of the host
    /// </summary>
    private readonly IUnitManager _units;

    /// <summary>
    /// The configuration of the appliance
    /// </summary>
    private readonly ApplianceStore _appliance;

    /// <summary>
    /// The alerts
    /// </summary>
    private readonly AlertBoard _alerts;

    /// <summary>
    /// The machine of the appliance
    /// </summary>
    private readonly HostPlatform _platform;

    /// <summary>
    /// The settings of the panel
    /// </summary>
    private readonly PanelOptions _options;

    /// <summary>
    /// The log of the panel
    /// </summary>
    private readonly ILogger<BackupService> _log;

    /// <summary>
    /// The file of the settings
    /// </summary>
    private readonly string _file;

    /// <summary>
    /// The file of the services a backup stopped and has still to start
    /// </summary>
    private readonly string _stoppedFile;

    /// <summary>
    /// Lets one backup run at a time
    /// </summary>
    private readonly SemaphoreSlim _running = new SemaphoreSlim(1, 1);

    /// <summary>
    /// When the panel started, which the schedule follows before the first backup
    /// </summary>
    private readonly DateTimeOffset _started = DateTimeOffset.UtcNow;

    #endregion

    #region Constructor

    /// <summary>
    /// Creates the backups
    /// </summary>
    /// <param name="storage">The destinations of the backups</param>
    /// <param name="docker">The Docker Engine of the host</param>
    /// <param name="operations">The operations on the services</param>
    /// <param name="catalog">The catalog of the services</param>
    /// <param name="selection">What a backup leaves out</param>
    /// <param name="units">The service manager of the host</param>
    /// <param name="appliance">The configuration of the appliance</param>
    /// <param name="alerts">The alerts</param>
    /// <param name="platform">The machine of the appliance</param>
    /// <param name="options">The settings of the panel</param>
    /// <param name="log">The log of the panel</param>
    public BackupService(
        IBackupStorage storage,
        DockerHost docker,
        ServiceOperations operations,
        ServiceCatalog catalog,
        BackupSelection selection,
        IUnitManager units,
        ApplianceStore appliance,
        AlertBoard alerts,
        HostPlatform platform,
        IOptions<PanelOptions> options,
        ILogger<BackupService> log)
    {
        this._storage = storage;
        this._docker = docker;
        this._operations = operations;
        this._catalog = catalog;
        this._selection = selection;
        this._units = units;
        this._appliance = appliance;
        this._alerts = alerts;
        this._platform = platform;
        this._options = options.Value;
        this._log = log;
        this._file = Path.Combine(this._options.DataRoot, "panel", "backup.json");
        this._stoppedFile = Path.Combine(this._options.DataRoot, "panel", BackupSelection.StoppedFile);
        this.Settings = DataFile.Read(this._file, BackupSettings.Initial);
    }

    #endregion

    #region Public methods

    /// <summary>
    /// Takes the settings a restore put in place. A backup is written before its own outcome, so it holds the one of the
    /// backup before it: the last backup is the one restored. A machine without ZFS has no archive to back up to, so that
    /// destination goes, and the schedule and the number kept wait for the next one
    /// </summary>
    /// <param name="made">When the backup restored was made</param>
    public void Resume(DateTimeOffset made)
    {
        BackupSettings restored = DataFile.Read(this._file, BackupSettings.Initial);
        BackupDestination? destination = restored.Destination is { Kind: BackupDestinationKind.Archive } && !this._platform.Zfs ? null : restored.Destination;
        this.Save(restored with { Destination = destination, LastRun = made, LastError = null });
    }

    /// <summary>
    /// Changes the settings
    /// </summary>
    /// <param name="settings">The settings</param>
    public void Save(BackupSettings settings)
    {
        DataFile.Write(this._file, settings, true);
        this.Settings = settings;
        this.Changed?.Invoke();
    }

    /// <summary>
    /// Checks that backups can be written at a destination, with an empty file that then goes
    /// </summary>
    /// <param name="destination">The destination</param>
    /// <param name="cancellation">Cancels the check</param>
    /// <returns>A task that completes when the file was written and deleted</returns>
    /// <exception cref="DestinationNotWritableException">The destination is there and takes no file</exception>
    public async Task CheckAsync(BackupDestination destination, CancellationToken cancellation)
    {
        string file = BackupFile.PartialNameFor(this.HostName);
        await using IBackupFolder folder = await this._storage.OpenAsync(destination, cancellation);
        try
        {
            await folder.OpenWrite(file).DisposeAsync();
            await folder.DeleteAsync(file, cancellation);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            throw new DestinationNotWritableException(error);
        }
    }

    /// <summary>
    /// Makes a backup now to the destination of the settings
    /// </summary>
    /// <returns>A task that completes when the backup is made or failed; a failure is recorded and thrown</returns>
    public async Task RunAsync()
    {
        BackupDestination destination = this.Settings.Destination ?? throw new InvalidOperationException("no destination");
        if (this._operations.Busy)
            throw new InvalidOperationException("another operation is in progress");
        if (!await this._running.WaitAsync(0))
            throw new InvalidOperationException("a backup is in progress");

        try
        {
            this.Running = true;
            this.Changed?.Invoke();
            await this._operations.ExclusiveAsync(() => this.BackUpAsync(destination, CancellationToken.None));
            this.Save(this.Settings with { LastRun = DateTimeOffset.UtcNow, LastError = null });
            this._alerts.Record(AlertSeverity.Success, AlertCode.BackupSucceeded, destination.ToString());
        }
        catch (Exception error)
        {
            this.Save(this.Settings with { LastRun = DateTimeOffset.UtcNow, LastError = error.Message });
            this._alerts.Record(AlertSeverity.Failure, AlertCode.BackupFailed, destination.ToString(), error.Message);
            throw;
        }
        finally
        {
            this.Running = false;
            this._running.Release();
            this.Changed?.Invoke();
        }
    }

    /// <summary>
    /// The backups at the destination of the settings
    /// </summary>
    /// <param name="cancellation">Cancels the reading</param>
    /// <returns>The backups, the newest first</returns>
    public async Task<IReadOnlyList<BackupFile>> ListAsync(CancellationToken cancellation)
    {
        BackupDestination destination = this.Settings.Destination ?? throw new InvalidOperationException("no destination");
        await using IBackupFolder folder = await this._storage.OpenAsync(destination, cancellation);
        return await folder.ListAsync(cancellation);
    }

    #endregion

    #region Protected methods

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // The next time follows the last backup, or the start of the panel before the first one; a time missed while the
        // appliance was off runs at its start, and one that finds an operation running waits for its end. The settings and
        // the time zone are read again every minute
        while (!stoppingToken.IsCancellationRequested)
        {
            await this.ResumeServicesAsync();
            if (this.NextRun <= DateTimeOffset.UtcNow && this.Settings.Destination is not null && this._appliance.Current.SetupComplete && !this.Running && !this._operations.Busy)
            {
                try
                {
                    await this.RunAsync();
                }
                catch (Exception error)
                {
                    this._log.LogWarning(error, "The scheduled backup failed");
                }
            }
            await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
        }
    }

    #endregion

    #region Private methods

    /// <summary>
    /// Stops the services that write their data, writes the archive under a temporary name and gives it its name,
    /// starts the services again, then deletes the backups beyond the number kept. A backup that fails leaves no file
    /// </summary>
    /// <param name="destination">The destination</param>
    /// <param name="cancellation">Cancels the backup</param>
    /// <returns>A task that completes when the backup is made</returns>
    private async Task BackUpAsync(BackupDestination destination, CancellationToken cancellation)
    {
        string hostName = this.HostName;
        DateTimeOffset created = DateTimeOffset.UtcNow;
        string partial = BackupFile.PartialNameFor(hostName);
        await using IBackupFolder folder = await this._storage.OpenAsync(destination, cancellation);
        try
        {
            try
            {
                await this.StopWritersAsync(cancellation);
                await using (Stream output = folder.OpenWrite(partial))
                    await BackupArchive.WriteAsync(
                        output, new BackupManifest(hostName, ServiceBoard.PanelVersion, created), this._options.DataRoot, this._selection, cancellation);
            }
            finally
            {
                await this.StartStoppedAsync();
            }
            await folder.RenameAsync(partial, BackupFile.NameFor(hostName, created), cancellation);
        }
        catch
        {
            try
            {
                await folder.DeleteAsync(partial, CancellationToken.None);
            }
            catch (Exception error)
            {
                this._log.LogWarning(error, "The file of a failed backup stays until the next backup replaces it");
            }
            throw;
        }

        foreach (BackupFile expired in BackupFile.Expired(await folder.ListAsync(cancellation), hostName, this.Settings.Keep))
            await folder.DeleteAsync(expired.FileName, cancellation);
    }

    /// <summary>
    /// Stops the services that write their data and run now, once a file names them: Docker leaves a stopped container
    /// stopped at the next boot, and the panel starts them again from the file even after a power cut
    /// </summary>
    /// <param name="cancellation">Cancels the requests</param>
    /// <returns>A task that completes when the services are stopped</returns>
    private async Task StopWritersAsync(CancellationToken cancellation)
    {
        IReadOnlyDictionary<ServiceId, Docker.DotNet.Models.ContainerListResponse> containers = await this._docker.ServiceContainersAsync(cancellation);
        List<ServiceId> running = this._catalog.Entries.Reverse()
            .Where(entry => entry.WritesData && containers.GetValueOrDefault(entry.Id)?.State == "running")
            .Select(entry => entry.Id)
            .ToList();
        bool player = await this._units.StateAsync(this._options.LuxPlayerUnit) == UnitState.Active;

        List<ServiceId> stopped = player ? [.. running, ServiceId.LuxPlayer] : running;
        DataFile.Write(this._stoppedFile, DataFile.Read<List<ServiceId>>(this._stoppedFile, []).Union(stopped).ToList());
        foreach (ServiceId service in running)
            await this._docker.StopAsync(containers[service].ID, cancellation);
        if (player)
            await this._units.StopAsync(this._options.LuxPlayerUnit);
    }

    /// <summary>
    /// Starts the services a backup stopped, the last one stopped first; one that does not start stays in the file and
    /// is tried again
    /// </summary>
    /// <returns>A task that completes when each one was started or tried</returns>
    private async Task StartStoppedAsync()
    {
        List<ServiceId> stopped = DataFile.Read<List<ServiceId>>(this._stoppedFile, []);
        foreach (ServiceId service in Enumerable.Reverse(stopped).ToList())
        {
            try
            {
                if (service == ServiceId.LuxPlayer)
                {
                    if (await this._units.StateAsync(this._options.LuxPlayerUnit) != UnitState.Active)
                        await this._units.RestartAsync(this._options.LuxPlayerUnit);
                }
                else if ((await this._docker.ServiceContainersAsync(CancellationToken.None)).TryGetValue(service, out Docker.DotNet.Models.ContainerListResponse? container))
                {
                    await this._docker.StartAsync(container.ID, CancellationToken.None);
                }
                stopped.Remove(service);
                DataFile.Write(this._stoppedFile, stopped);
            }
            catch (Exception error)
            {
                this._log.LogWarning(error, "{Service}, stopped by a backup, did not start", service);
            }
        }
    }

    /// <summary>
    /// Starts the services an interrupted backup left stopped, unless an operation or a backup runs
    /// </summary>
    /// <returns>A task that completes when each one was started or tried</returns>
    private async Task ResumeServicesAsync()
    {
        if (this._operations.Busy || !await this._running.WaitAsync(0))
            return;
        try
        {
            await this.StartStoppedAsync();
        }
        finally
        {
            this._running.Release();
        }
    }

    #endregion

    #region Properties

    /// <summary>
    /// The settings
    /// </summary>
    public BackupSettings Settings { get; private set; }

    /// <summary>
    /// Whether a backup runs
    /// </summary>
    public bool Running { get; private set; }

    /// <summary>
    /// When the next backup of the schedule runs: after the last backup, or after the start of the panel before the
    /// first one
    /// </summary>
    public DateTimeOffset NextRun => this.Settings.Schedule.Next(this.Settings.LastRun ?? this._started, this.Zone);

    /// <summary>
    /// The name of the appliance in the names of the files
    /// </summary>
    private string HostName => this._appliance.Current.HostName ?? "lux";

    /// <summary>
    /// The time zone of the appliance, the one of the panel when the host does not know it
    /// </summary>
    private TimeZoneInfo Zone => TimeZoneInfo.TryFindSystemTimeZoneById(this._options.TimeZone, out TimeZoneInfo? zone) ? zone : TimeZoneInfo.Local;

    #endregion

    #region Events

    /// <summary>
    /// Raised when the settings change or a backup starts or ends
    /// </summary>
    public event Action? Changed;

    #endregion
}

/// <summary>
/// The settings of the backups and the outcome of the last one
/// </summary>
/// <param name="Destination">Where the backups go, none until chosen, which holds the schedule</param>
/// <param name="Schedule">When they run</param>
/// <param name="Keep">How many backups of the appliance stay at the destination</param>
/// <param name="LastRun">When the last backup ended</param>
/// <param name="LastError">Why the last backup failed, none when it succeeded</param>
public sealed record BackupSettings(BackupDestination? Destination, BackupSchedule Schedule, int Keep, DateTimeOffset? LastRun, string? LastError)
{
    #region Properties

    /// <summary>
    /// The settings of a new appliance: weekly at night, the last four kept, no destination yet
    /// </summary>
    public static BackupSettings Initial { get; } = new BackupSettings(null, BackupSchedule.Default, 4, null, null);

    #endregion
}
