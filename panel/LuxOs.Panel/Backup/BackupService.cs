using System.Text.Json;
using System.Text.Json.Serialization;
using LuxOs.Panel.Alerts;
using LuxOs.Panel.Catalog;
using LuxOs.Panel.Configuration;
using LuxOs.Panel.Containers;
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
    #region Static fields

    /// <summary>
    /// The format of the file of the settings
    /// </summary>
    private static readonly JsonSerializerOptions s_json = new JsonSerializerOptions(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>
    /// The services that write their data while they run, in the order they stop
    /// </summary>
    private static readonly ServiceId[] s_writers = [ServiceId.Roon, ServiceId.Lms, ServiceId.LuxDsp];

    #endregion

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
    /// The catalog of the services
    /// </summary>
    private readonly ServiceCatalog _catalog;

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
    /// <param name="catalog">The catalog of the services</param>
    /// <param name="units">The service manager of the host</param>
    /// <param name="appliance">The configuration of the appliance</param>
    /// <param name="alerts">The alerts</param>
    /// <param name="options">The settings of the panel</param>
    /// <param name="log">The log of the panel</param>
    public BackupService(
        IBackupStorage storage,
        DockerHost docker,
        ServiceCatalog catalog,
        IUnitManager units,
        ApplianceStore appliance,
        AlertBoard alerts,
        IOptions<PanelOptions> options,
        ILogger<BackupService> log)
    {
        this._storage = storage;
        this._docker = docker;
        this._catalog = catalog;
        this._units = units;
        this._appliance = appliance;
        this._alerts = alerts;
        this._options = options.Value;
        this._log = log;
        this._file = Path.Combine(this._options.DataRoot, "panel", "backup.json");
        this.Settings = this.Read();
    }

    #endregion

    #region Public methods

    /// <summary>
    /// Takes the settings a restore put in place. A backup is written before its own outcome, so it holds the one of the
    /// backup before it: the last backup is the one restored
    /// </summary>
    /// <param name="made">When the backup restored was made</param>
    /// <returns>A task that completes when the settings are written</returns>
    public Task ResumeAsync(DateTimeOffset made) => this.SaveAsync(this.Read() with { LastRun = made, LastError = null });

    /// <summary>
    /// Changes the settings
    /// </summary>
    /// <param name="settings">The settings</param>
    /// <returns>A task that completes when they are written</returns>
    public async Task SaveAsync(BackupSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(this._file)!);
        string temporary = this._file + ".new";
        await File.WriteAllTextAsync(temporary, string.Empty);
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(temporary, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        await File.WriteAllTextAsync(temporary, JsonSerializer.Serialize(settings, s_json));
        File.Move(temporary, this._file, true);
        this.Settings = settings;
        this.Changed?.Invoke();
    }

    /// <summary>
    /// Makes a backup now to the destination of the settings
    /// </summary>
    /// <returns>A task that completes when the backup is made or failed; a failure is recorded and thrown</returns>
    public async Task RunAsync()
    {
        BackupDestination destination = this.Settings.Destination ?? throw new InvalidOperationException("no destination");
        if (!await this._running.WaitAsync(0))
            throw new InvalidOperationException("a backup is running");

        try
        {
            this.Running = true;
            this.Changed?.Invoke();
            await this.BackUpAsync(destination, CancellationToken.None);
            await this.SaveAsync(this.Settings with { LastRun = DateTimeOffset.UtcNow, LastError = null });
            this._alerts.Record(AlertSeverity.Success, AlertCode.BackupSucceeded, destination.ToString());
        }
        catch (Exception error)
        {
            await this.SaveAsync(this.Settings with { LastRun = DateTimeOffset.UtcNow, LastError = error.Message });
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
        // appliance was off runs at its start. The settings and the time zone are read again every minute
        while (!stoppingToken.IsCancellationRequested)
        {
            if (this.NextRun <= DateTimeOffset.UtcNow && this.Settings.Destination is not null && this._appliance.Current.SetupComplete && !this.Running)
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
    /// Reads the file of the settings
    /// </summary>
    /// <returns>The settings, the initial ones without a file</returns>
    private BackupSettings Read() => File.Exists(this._file)
        ? JsonSerializer.Deserialize<BackupSettings>(File.ReadAllText(this._file), s_json)!
        : BackupSettings.Initial;

    /// <summary>
    /// Stops the services that write their data, writes the archive under a temporary name and gives it its name,
    /// starts the services again, then deletes the backups beyond the number kept
    /// </summary>
    /// <param name="destination">The destination</param>
    /// <param name="cancellation">Cancels the backup</param>
    /// <returns>A task that completes when the backup is made</returns>
    private async Task BackUpAsync(BackupDestination destination, CancellationToken cancellation)
    {
        string hostName = this._appliance.Current.HostName ?? "lux";
        DateTimeOffset created = DateTimeOffset.UtcNow;
        string name = BackupFile.NameFor(hostName, created);
        await using IBackupFolder folder = await this._storage.OpenAsync(destination, cancellation);

        List<string> stopped = [];
        bool playerStopped = false;
        try
        {
            IReadOnlyDictionary<ServiceId, Docker.DotNet.Models.ContainerListResponse> containers = await this._docker.ServiceContainersAsync(cancellation);
            foreach (ServiceId service in s_writers)
            {
                if (containers.TryGetValue(service, out Docker.DotNet.Models.ContainerListResponse? container) && container.State == "running")
                {
                    await this._docker.StopAsync(container.ID, cancellation);
                    stopped.Add(container.ID);
                }
            }
            if (await this._units.StateAsync(this._options.LuxPlayerUnit) == UnitState.Active)
            {
                await this._units.StopAsync(this._options.LuxPlayerUnit);
                playerStopped = true;
            }

            await using (Stream output = folder.OpenWrite(name + ".partial"))
                await BackupArchive.WriteAsync(output, new BackupManifest(hostName, ServiceBoard.PanelVersion, created), this._options.DataRoot, cancellation);
        }
        finally
        {
            foreach (string id in Enumerable.Reverse(stopped))
                await this._docker.StartAsync(id, CancellationToken.None);
            if (playerStopped)
                await this._units.RestartAsync(this._options.LuxPlayerUnit);
        }

        await folder.RenameAsync(name + ".partial", name, cancellation);
        foreach (BackupFile expired in BackupFile.Expired(await folder.ListAsync(cancellation), hostName, this.Settings.Keep))
            await folder.DeleteAsync(expired.FileName, cancellation);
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
