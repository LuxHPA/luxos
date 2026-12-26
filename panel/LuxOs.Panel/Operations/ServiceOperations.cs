using LuxOs.Panel.Alerts;
using LuxOs.Panel.Catalog;
using LuxOs.Panel.Containers;
using LuxOs.Panel.Player;
using LuxOs.Panel.Releases;
using LuxOs.Panel.Setup;

namespace LuxOs.Panel.Operations;

/// <summary>
/// The operations on the services, one at a time for the whole panel: install, uninstall, update and restart. An operation
/// goes on when the page that asked for it closes; the outcome of an update is recorded among the alerts
/// </summary>
public sealed class ServiceOperations
{
    #region Fields

    /// <summary>
    /// The catalog
    /// </summary>
    private readonly ServiceCatalog _catalog;

    /// <summary>
    /// The state of the services
    /// </summary>
    private readonly ServiceBoard _board;

    /// <summary>
    /// The containers of the services, on an appliance that has them
    /// </summary>
    private readonly ContainerServices? _containers;

    /// <summary>
    /// LuxPlayer
    /// </summary>
    private readonly LuxPlayerInstaller _player;

    /// <summary>
    /// LuxDSP and LuxPlayer
    /// </summary>
    private readonly LuxSuite _lux;

    /// <summary>
    /// The releases of Lux
    /// </summary>
    private readonly LuxReleases _releases;

    /// <summary>
    /// The registries of the images
    /// </summary>
    private readonly ImageRegistry _registry;

    /// <summary>
    /// The update of the panel by itself, on an appliance that runs it in a container
    /// </summary>
    private readonly PanelUpdate? _panel;

    /// <summary>
    /// The alerts
    /// </summary>
    private readonly AlertBoard _alerts;

    /// <summary>
    /// The API of LuxDSP, on an appliance that can have it
    /// </summary>
    private readonly LuxDspClient? _luxDsp;

    /// <summary>
    /// The configuration of the appliance, which names its media server
    /// </summary>
    private readonly ApplianceStore _appliance;

    /// <summary>
    /// Stops the operations when the panel stops
    /// </summary>
    private readonly CancellationToken _stopping;

    /// <summary>
    /// Lets one operation run at a time
    /// </summary>
    private readonly SemaphoreSlim _running = new SemaphoreSlim(1, 1);

    #endregion

    #region Constructor

    /// <summary>
    /// Creates the operations
    /// </summary>
    /// <param name="catalog">The catalog</param>
    /// <param name="board">The state of the services</param>
    /// <param name="player">LuxPlayer</param>
    /// <param name="lux">LuxDSP and LuxPlayer</param>
    /// <param name="releases">The releases of Lux</param>
    /// <param name="registry">The registries of the images</param>
    /// <param name="alerts">The alerts</param>
    /// <param name="appliance">The configuration of the appliance</param>
    /// <param name="lifetime">The life of the panel</param>
    /// <param name="containers">The containers of the services, on an appliance that has them</param>
    /// <param name="panel">The update of the panel by itself, on an appliance that runs it in a container</param>
    /// <param name="luxDsp">The API of LuxDSP, on an appliance that can have it</param>
    public ServiceOperations(
        ServiceCatalog catalog,
        ServiceBoard board,
        LuxPlayerInstaller player,
        LuxSuite lux,
        LuxReleases releases,
        ImageRegistry registry,
        AlertBoard alerts,
        ApplianceStore appliance,
        IHostApplicationLifetime lifetime,
        ContainerServices? containers = null,
        PanelUpdate? panel = null,
        LuxDspClient? luxDsp = null)
    {
        this._catalog = catalog;
        this._board = board;
        this._containers = containers;
        this._player = player;
        this._lux = lux;
        this._releases = releases;
        this._registry = registry;
        this._panel = panel;
        this._alerts = alerts;
        this._luxDsp = luxDsp;
        this._appliance = appliance;
        this._stopping = lifetime.ApplicationStopping;
    }

    #endregion

    #region Public methods

    /// <summary>
    /// Installs a service at its current version: for LuxDSP and LuxPlayer the version of the other one when installed,
    /// otherwise the latest of Lux; for the other images their latest release tag. LuxDSP and a media server, installed
    /// one after the other in either order, are linked: the media server becomes the source of LuxDSP
    /// </summary>
    /// <param name="id">The service</param>
    /// <param name="link">Whether to link LuxDSP to the media server of the appliance</param>
    /// <returns>A task that completes when the service runs</returns>
    public Task InstallAsync(ServiceId id, bool link = true) => this.RunAsync(id, OperationKind.Install, async cancellation =>
    {
        CatalogEntry entry = this._catalog[id];
        if (this._catalog.Blocker(id, this._board.Statuses.Where(status => status.Installed).Select(status => status.Entry.Id)) is CatalogEntry blocker)
            throw new InvalidOperationException($"{blocker.Name} is installed");

        if (entry.Update == UpdatePolicy.Lux)
        {
            LuxRelease latest = await this._releases.LatestAsync(cancellation)
                ?? throw new InvalidOperationException("no version of Lux is released");
            await this._lux[id].InstallAsync(latest, cancellation);
        }
        else
        {
            ContainerBlueprint blueprint = entry.Container!;
            SemanticVersion tag = await this.LatestTagAsync(blueprint.Repository, cancellation);
            await this._containers!.InstallAsync(id, blueprint, tag.ToString(), cancellation);
        }
        if (entry.Removable)
            await this._appliance.UpdateAsync(settings => settings with { Services = [.. (settings.Services ?? []).Union([id])] });

        if (link)
        {
            IEnumerable<CatalogEntry> installed = this._board.Statuses.Where(status => status.Installed && status.Entry.Id != id).Select(status => status.Entry);
            if (id == ServiceId.LuxDsp && installed.FirstOrDefault(other => other.MediaServer) is CatalogEntry server)
                await this._luxDsp!.UseLocalSourceAsync(server.Id, cancellation);
            else if (entry.MediaServer && installed.Any(other => other.Id == ServiceId.LuxDsp))
                await this._luxDsp!.UseLocalSourceAsync(id, cancellation);
        }
    });

    /// <summary>
    /// Uninstalls a service; the music is never touched
    /// </summary>
    /// <param name="id">The service, one that can be uninstalled</param>
    /// <param name="deleteData">Whether its data goes too; LuxPlayer keeps the identity of the player either way</param>
    /// <returns>A task that completes when the service is gone</returns>
    public Task UninstallAsync(ServiceId id, bool deleteData) => this.RunAsync(id, OperationKind.Uninstall, async cancellation =>
    {
        CatalogEntry entry = this._catalog[id];
        if (!entry.Removable)
            throw new InvalidOperationException($"{entry.Name} cannot be uninstalled");

        if (id == ServiceId.LuxPlayer)
            await this._player.UninstallAsync();
        else
            await this._containers!.UninstallAsync(entry.Container!, deleteData, cancellation);
        await this._appliance.UpdateAsync(settings => settings with { Services = [.. (settings.Services ?? []).Except([id])] });
    });

    /// <summary>
    /// Moves LuxDSP or LuxPlayer to its version in a release of Lux
    /// </summary>
    /// <param name="id">LuxDSP or LuxPlayer</param>
    /// <param name="release">The release of Lux</param>
    /// <returns>A task that completes when the service runs the version</returns>
    public Task UpdateLuxAsync(ServiceId id, LuxRelease release) => this.RunAsync(id, OperationKind.Update, async cancellation =>
    {
        string version = release.VersionOf(id)?.ToString() ?? string.Empty;
        try
        {
            await this._lux[id].InstallAsync(release, cancellation);
            this._alerts.Record(AlertSeverity.Success, AlertCode.UpdateSucceeded, id.ToString(), version);
        }
        catch (Exception error)
        {
            this._alerts.Record(AlertSeverity.Failure, AlertCode.UpdateFailed, id.ToString(), version, error.Message);
            throw;
        }
    });

    /// <summary>
    /// Moves a service updated by its image to a release tag; the panel hands its own update to a container of the new
    /// image, and the pages reconnect to the new panel
    /// </summary>
    /// <param name="id">The service</param>
    /// <param name="version">The release tag</param>
    /// <returns>A task that completes when the service runs the version, or for the panel when its replacement started</returns>
    public Task UpdateImageAsync(ServiceId id, SemanticVersion version) => this.RunAsync(id, OperationKind.Update, async cancellation =>
    {
        CatalogEntry entry = this._catalog[id];
        try
        {
            if (id == ServiceId.Panel)
                await this._panel!.StartAsync(version, cancellation);
            else
                await this._containers!.UpdateAsync(id, entry.Container!, version.ToString(), cancellation);
            this._alerts.Record(AlertSeverity.Success, AlertCode.UpdateSucceeded, id.ToString(), version.ToString());
        }
        catch (Exception error)
        {
            this._alerts.Record(AlertSeverity.Failure, AlertCode.UpdateFailed, id.ToString(), version.ToString(), error.Message);
            throw;
        }
    });

    /// <summary>
    /// Restarts a service, or starts it when it does not run
    /// </summary>
    /// <param name="id">The service, LuxPlayer or one in a container</param>
    /// <returns>A task that completes when the container started, or for LuxPlayer when its restart is asked</returns>
    public Task RestartAsync(ServiceId id) => this.RunAsync(id, OperationKind.Restart, cancellation => id == ServiceId.LuxPlayer
        ? this._player.RestartAsync()
        : this._containers!.RestartAsync(this._catalog[id].Container!, cancellation));

    /// <summary>
    /// Creates the container of a service again at the version it runs, with the settings its blueprint gives now, as
    /// the graphics card of LuxDSP
    /// </summary>
    /// <param name="id">The service, one in a container</param>
    /// <returns>A task that completes when the new container runs</returns>
    public Task ReconfigureAsync(ServiceId id) => this.RunAsync(id, OperationKind.Update, cancellation =>
        this._containers!.ReconfigureAsync(id, this._catalog[id].Container!, cancellation));

    /// <summary>
    /// Runs a work that stops or changes the services with no operation next to it, as a backup
    /// </summary>
    /// <param name="work">The work</param>
    /// <returns>A task that completes when the work ends</returns>
    /// <exception cref="InvalidOperationException">An operation runs</exception>
    public Task ExclusiveAsync(Func<Task> work) => this.RunAsync(null, _ => work());

    #endregion

    #region Private methods

    /// <summary>
    /// Runs an operation on a service
    /// </summary>
    /// <param name="service">The service it acts on</param>
    /// <param name="kind">What it does</param>
    /// <param name="operation">The operation</param>
    /// <returns>A task that completes when the operation ends</returns>
    private Task RunAsync(ServiceId service, OperationKind kind, Func<CancellationToken, Task> operation) =>
        this.RunAsync(new RunningOperation(service, kind), operation);

    /// <summary>
    /// Runs a work when none runs, then reads the state of the services again
    /// </summary>
    /// <param name="running">The operation on a service it is, if it is one</param>
    /// <param name="work">The work</param>
    /// <returns>A task that completes when the work ends</returns>
    private async Task RunAsync(RunningOperation? running, Func<CancellationToken, Task> work)
    {
        if (!await this._running.WaitAsync(0))
            throw new InvalidOperationException("another operation is running");

        try
        {
            this.Running = running;
            this.Busy = true;
            this.Changed?.Invoke();
            await work(this._stopping);
        }
        finally
        {
            this.Running = null;
            this.Busy = false;
            this._running.Release();
            await this._board.RefreshAsync(CancellationToken.None);
            this.Changed?.Invoke();
        }
    }

    /// <summary>
    /// The latest release tag of an image
    /// </summary>
    /// <param name="repository">The image repository</param>
    /// <param name="cancellation">Cancels the requests</param>
    /// <returns>The tag</returns>
    private async Task<SemanticVersion> LatestTagAsync(string repository, CancellationToken cancellation) =>
        await this._registry.HighestVersionAsync(repository, cancellation)
        ?? throw new InvalidOperationException($"{repository} has no release tag");

    #endregion

    #region Properties

    /// <summary>
    /// The operation running, or <see langword="null"/> when none runs
    /// </summary>
    public RunningOperation? Running { get; private set; }

    /// <summary>
    /// Whether an operation or another exclusive work runs, and no operation can start
    /// </summary>
    public bool Busy { get; private set; }

    #endregion

    #region Events

    /// <summary>
    /// Raised when an operation starts and ends
    /// </summary>
    public event Action? Changed;

    #endregion
}

/// <summary>
/// An operation running
/// </summary>
/// <param name="Service">The service it acts on</param>
/// <param name="Kind">What it does</param>
public sealed record RunningOperation(ServiceId Service, OperationKind Kind);

/// <summary>
/// What an operation does
/// </summary>
public enum OperationKind
{
    /// <summary>
    /// Installs a service
    /// </summary>
    Install,

    /// <summary>
    /// Uninstalls a service
    /// </summary>
    Uninstall,

    /// <summary>
    /// Updates a service
    /// </summary>
    Update,

    /// <summary>
    /// Restarts a service
    /// </summary>
    Restart,
}
