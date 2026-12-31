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
    /// The containers of the services
    /// </summary>
    private readonly ContainerServices _containers;

    /// <summary>
    /// LuxPlayer
    /// </summary>
    private readonly LuxPlayerInstaller _player;

    /// <summary>
    /// The services released with Lux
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
    /// The update of the panel by itself
    /// </summary>
    private readonly PanelUpdate _panel;

    /// <summary>
    /// The alerts
    /// </summary>
    private readonly AlertBoard _alerts;

    /// <summary>
    /// The API of LuxDSP
    /// </summary>
    private readonly LuxDspClient _luxDsp;

    /// <summary>
    /// The configuration of the appliance, which names its services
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
    /// <param name="containers">The containers of the services</param>
    /// <param name="player">LuxPlayer</param>
    /// <param name="lux">The services released with Lux</param>
    /// <param name="releases">The releases of Lux</param>
    /// <param name="registry">The registries of the images</param>
    /// <param name="panel">The update of the panel by itself</param>
    /// <param name="alerts">The alerts</param>
    /// <param name="luxDsp">The API of LuxDSP</param>
    /// <param name="appliance">The configuration of the appliance</param>
    /// <param name="lifetime">The life of the panel</param>
    public ServiceOperations(
        ServiceCatalog catalog,
        ServiceBoard board,
        ContainerServices containers,
        LuxPlayerInstaller player,
        LuxSuite lux,
        LuxReleases releases,
        ImageRegistry registry,
        PanelUpdate panel,
        AlertBoard alerts,
        LuxDspClient luxDsp,
        ApplianceStore appliance,
        IHostApplicationLifetime lifetime)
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
    /// Installs a service at its current version: for those of Lux their latest release, for the other images their latest
    /// release tag. LuxDSP and a media server, installed one after the other in either order, are linked: the media
    /// server becomes the source of LuxDSP. So are LuxDSP and LuxController, which gets the address of LuxDSP
    /// </summary>
    /// <param name="id">The service</param>
    /// <param name="link">Whether to link LuxDSP to the media server of the appliance</param>
    /// <returns>A task that completes when the service runs</returns>
    public Task InstallAsync(ServiceId id, bool link = true) => this.RunAsync(id, OperationKind.Install, async cancellation =>
    {
        CatalogEntry entry = this._catalog[id];
        if (this._catalog.Blocker(id, this._board.Statuses.Where(status => status.Installed).Select(status => status.Entry.Id)) is CatalogEntry blocker)
            throw new InvalidOperationException($"{blocker.Name} is installed");

        if (id == ServiceId.LuxController)
            await this.LinkControllerAsync(cancellation);
        if (entry.Update == UpdatePolicy.Lux)
        {
            LuxRelease latest = await this._releases.LatestAsync(cancellation)
                ?? throw new InvalidOperationException("no version of Lux has been released");
            await this._lux[id].InstallAsync(latest, cancellation);
        }
        else
        {
            ContainerBlueprint blueprint = entry.Container!;
            SemanticVersion tag = await this.LatestTagAsync(blueprint.Repository, cancellation);
            await this._containers.InstallAsync(id, blueprint, tag.ToString(), cancellation);
        }
        if (entry.Removable)
            await this._appliance.UpdateAsync(settings => settings with { Services = [.. (settings.Services ?? []).Union([id])] });
        if (id == ServiceId.LuxDsp)
            await this.LinkControllerAsync(cancellation);

        if (link)
        {
            IEnumerable<CatalogEntry> installed = this._board.Statuses.Where(status => status.Installed && status.Entry.Id != id).Select(status => status.Entry);
            if (id == ServiceId.LuxDsp && installed.FirstOrDefault(other => other.MediaServer) is CatalogEntry server)
                await this._luxDsp.UseSourceAsync(server.Source!, cancellation);
            else if (entry.MediaServer && installed.Any(other => other.Id == ServiceId.LuxDsp))
                await this._luxDsp.UseSourceAsync(entry.Source!, cancellation);
        }
    });

    /// <summary>
    /// Uninstalls a service; the music is never touched. Without LuxDSP, LuxController looks for one on the network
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
            await this._containers.UninstallAsync(entry.Container!, deleteData, cancellation);
        await this._appliance.UpdateAsync(settings => settings with { Services = [.. (settings.Services ?? []).Except([id])] });
        if (id == ServiceId.LuxDsp)
            await this.LinkControllerAsync(cancellation);
    });

    /// <summary>
    /// Moves a service of Lux to its version in a release
    /// </summary>
    /// <param name="id">The service</param>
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
                await this._panel.StartAsync(version, cancellation);
            else
                await this._containers.UpdateAsync(id, entry.Container!, version.ToString(), cancellation);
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
        : this._containers.RestartAsync(this._catalog[id].Container!, cancellation));

    /// <summary>
    /// Creates the container of a service again at the version it runs, with the settings its blueprint gives now, as
    /// the graphics card of LuxDSP
    /// </summary>
    /// <param name="id">The service, one in a container</param>
    /// <returns>A task that completes when the new container runs</returns>
    public Task ReconfigureAsync(ServiceId id) => this.RunAsync(id, OperationKind.Update, cancellation =>
        this._containers.ReconfigureAsync(id, this._catalog[id].Container!, cancellation));

    /// <summary>
    /// Gives LuxController the address LuxDSP has now, when it has another and no other operation runs
    /// </summary>
    /// <returns>A task that completes when LuxController has the address</returns>
    public async Task FollowLuxDspAsync()
    {
        if (this.Busy)
            return;

        string? address = await this.LuxDspAddressAsync(this._stopping);
        if (address != this._appliance.Current.LuxDspAddress || !await this.ControllerHasAsync(address, this._stopping))
            await this.RunAsync(null, this.LinkControllerAsync);
    }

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
            throw new InvalidOperationException("another operation is in progress");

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
    /// Keeps the address of the LuxDSP of the appliance in its configuration, and creates the container of LuxController
    /// again with it when it has another
    /// </summary>
    /// <param name="cancellation">Cancels the requests</param>
    /// <returns>A task that completes when LuxController has the address</returns>
    private async Task LinkControllerAsync(CancellationToken cancellation)
    {
        string? address = await this.LuxDspAddressAsync(cancellation);
        if (address != this._appliance.Current.LuxDspAddress)
            await this._appliance.UpdateAsync(settings => settings with { LuxDspAddress = address });
        if (!await this.ControllerHasAsync(address, cancellation))
            await this._containers.ReconfigureAsync(ServiceId.LuxController, this._catalog[ServiceId.LuxController].Container!, cancellation);
    }

    /// <summary>
    /// Whether the container of LuxController, when there is one, has an address of LuxDSP
    /// </summary>
    /// <param name="address">The address, or <see langword="null"/> for none</param>
    /// <param name="cancellation">Cancels the request</param>
    /// <returns>Whether nothing is left to give it</returns>
    private async Task<bool> ControllerHasAsync(string? address, CancellationToken cancellation) =>
        await this._containers.VariablesAsync(this._catalog[ServiceId.LuxController].Container!, cancellation) is not IList<string> variables
        || LuxControllerBlueprint.LuxDspAddressOf(variables) == address;

    /// <summary>
    /// The address of the LuxDSP of the appliance on the home network, the last known while no network is connected
    /// </summary>
    /// <param name="cancellation">Cancels the reading of the container and of the network</param>
    /// <returns>The address and the port, or <see langword="null"/> without LuxDSP</returns>
    private async Task<string?> LuxDspAddressAsync(CancellationToken cancellation)
    {
        return await this._containers.InstalledTagAsync(this._catalog[ServiceId.LuxDsp].Container!, cancellation) is null
            ? null
            : (await this._luxDsp.AddressAsync(cancellation))?.Authority ?? this._appliance.Current.LuxDspAddress;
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
