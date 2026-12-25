using System.Reflection;
using Docker.DotNet;
using Docker.DotNet.Models;
using LuxOs.Panel.Catalog;
using LuxOs.Panel.Configuration;
using LuxOs.Panel.Containers;
using LuxOs.Panel.Player;
using Microsoft.Extensions.Options;

namespace LuxOs.Panel.Operations;

/// <summary>
/// The state of every service of the catalog, read again on request and shared by all the pages
/// </summary>
public sealed class ServiceBoard
{
    #region Fields

    /// <summary>
    /// The catalog
    /// </summary>
    private readonly ServiceCatalog _catalog;

    /// <summary>
    /// The Docker Engine of the host, on an appliance with services in containers
    /// </summary>
    private readonly DockerHost? _docker;

    /// <summary>
    /// LuxPlayer
    /// </summary>
    private readonly LuxPlayerInstaller _player;

    /// <summary>
    /// The service manager of the host
    /// </summary>
    private readonly IUnitManager _units;

    /// <summary>
    /// The settings of the panel
    /// </summary>
    private readonly PanelOptions _options;

    /// <summary>
    /// Lets one reading run at a time
    /// </summary>
    private readonly SemaphoreSlim _reading = new SemaphoreSlim(1, 1);

    #endregion

    #region Constructor

    /// <summary>
    /// Creates the board
    /// </summary>
    /// <param name="catalog">The catalog</param>
    /// <param name="player">LuxPlayer</param>
    /// <param name="units">The service manager of the host</param>
    /// <param name="options">The settings of the panel</param>
    /// <param name="docker">The Docker Engine of the host, on an appliance with services in containers</param>
    public ServiceBoard(ServiceCatalog catalog, LuxPlayerInstaller player, IUnitManager units, IOptions<PanelOptions> options, DockerHost? docker = null)
    {
        this._catalog = catalog;
        this._docker = docker;
        this._player = player;
        this._units = units;
        this._options = options.Value;
        this.Statuses = catalog.Entries.Select(entry => new ServiceStatus(entry, ServiceState.Unknown, null, null)).ToList();
    }

    #endregion

    #region Public methods

    /// <summary>
    /// The state of a service
    /// </summary>
    /// <param name="id">The service</param>
    /// <returns>Its state at the last reading</returns>
    public ServiceStatus this[ServiceId id] => this.Statuses.Single(status => status.Entry.Id == id);

    /// <summary>
    /// Reads the state of every service again
    /// </summary>
    /// <param name="cancellation">Cancels the reading</param>
    /// <returns>A task that completes when <see cref="Statuses"/> holds the new reading</returns>
    public async Task RefreshAsync(CancellationToken cancellation)
    {
        await this._reading.WaitAsync(cancellation);
        try
        {
            IReadOnlyDictionary<ServiceId, ContainerListResponse>? containers = null;
            string? panelContainer = null;
            try
            {
                if (this._docker is DockerHost docker)
                {
                    containers = await docker.ServiceContainersAsync(cancellation);
                    panelContainer = (await docker.InspectAsync(this._options.PanelContainer, cancellation))?.ID;
                }
                this.DockerProblem = null;
            }
            catch (Exception error) when (error is HttpRequestException or IOException or TimeoutException or DockerApiException)
            {
                this.DockerProblem = error.Message;
            }

            List<ServiceStatus> statuses = [];
            foreach (CatalogEntry entry in this._catalog.Entries)
            {
                statuses.Add(entry.Id switch
                {
                    ServiceId.LuxPlayer => await this.PlayerStatusAsync(entry, cancellation),
                    ServiceId.Panel => new ServiceStatus(entry, ServiceState.Running, PanelVersion, panelContainer),
                    _ => ContainerStatus(entry, containers),
                });
            }
            this.Statuses = statuses;
        }
        finally
        {
            this._reading.Release();
        }
        this.Changed?.Invoke();
    }

    #endregion

    #region Private methods

    /// <summary>
    /// The state of a service in a container
    /// </summary>
    /// <param name="entry">The service</param>
    /// <param name="containers">The containers of the services, or <see langword="null"/> when Docker is out of reach</param>
    /// <returns>The state</returns>
    private static ServiceStatus ContainerStatus(CatalogEntry entry, IReadOnlyDictionary<ServiceId, ContainerListResponse>? containers)
    {
        if (containers is null)
            return new ServiceStatus(entry, ServiceState.Unknown, null, null);
        if (!containers.TryGetValue(entry.Id, out ContainerListResponse? container))
            return new ServiceStatus(entry, ServiceState.NotInstalled, null, null);

        ServiceState state = container.State switch
        {
            "running" => ServiceState.Running,
            "restarting" or "created" => ServiceState.Starting,
            _ => ServiceState.Stopped,
        };
        return new ServiceStatus(entry, state, ContainerServices.TagOf(container.Image), container.ID);
    }

    /// <summary>
    /// The state of LuxPlayer
    /// </summary>
    /// <param name="entry">LuxPlayer</param>
    /// <param name="cancellation">Cancels the reading</param>
    /// <returns>The state</returns>
    private async Task<ServiceStatus> PlayerStatusAsync(CatalogEntry entry, CancellationToken cancellation)
    {
        if (await this._player.InstalledVersionAsync(cancellation) is not { } version)
            return new ServiceStatus(entry, ServiceState.NotInstalled, null, null);

        ServiceState state = await this._units.StateAsync(this._options.LuxPlayerUnit) switch
        {
            UnitState.Active => ServiceState.Running,
            UnitState.Changing => ServiceState.Starting,
            UnitState.Unmanaged => ServiceState.Unmanaged,
            _ => ServiceState.Stopped,
        };
        return new ServiceStatus(entry, state, version.ToString(), null);
    }

    #endregion

    #region Properties

    /// <summary>
    /// The version of this panel
    /// </summary>
    public static string PanelVersion { get; } =
        typeof(ServiceBoard).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;

    /// <summary>
    /// The state of every service, in the order of the catalog, at the last reading
    /// </summary>
    public IReadOnlyList<ServiceStatus> Statuses { get; private set; }

    /// <summary>
    /// Why Docker was out of reach at the last reading, or <see langword="null"/> when it answered
    /// </summary>
    public string? DockerProblem { get; private set; }

    #endregion

    #region Events

    /// <summary>
    /// Raised after each reading
    /// </summary>
    public event Action? Changed;

    #endregion
}
