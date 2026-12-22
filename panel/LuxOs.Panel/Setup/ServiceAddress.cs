using LuxOs.Panel.Catalog;

namespace LuxOs.Panel.Setup;

/// <summary>
/// Where a service of the appliance is reached on the home network
/// </summary>
/// <param name="Service">The service</param>
/// <param name="Address">Its web address, or <see langword="null"/> for a service reached through its own app or with no interface</param>
public sealed record ServiceAddress(ServiceId Service, string? Address)
{
    #region Constants

    /// <summary>
    /// The port of the panel
    /// </summary>
    private const int PanelPort = 80;

    #endregion

    #region Public methods

    /// <summary>
    /// The services of a layout with their addresses on a host: the panel first, on its port without a number, then each
    /// service on its own port; Roon Server, LuxPlayer and Caddy have no web address
    /// </summary>
    /// <param name="layout">The layout</param>
    /// <param name="mediaServer">The media server chosen</param>
    /// <param name="host">The name or address of the host, as <c>lux-living-room.local</c></param>
    /// <param name="catalog">The catalog, with the ports of the services</param>
    /// <returns>The services with their addresses</returns>
    public static IReadOnlyList<ServiceAddress> Of(ApplianceLayout layout, ServiceId? mediaServer, string host, ServiceCatalog catalog) =>
    [
        new ServiceAddress(ServiceId.Panel, Url(host, PanelPort)),
        .. layout.Services(mediaServer).Select(service => new ServiceAddress(service, catalog[service].WebPort is int port ? Url(host, port) : null)),
    ];

    #endregion

    #region Private methods

    /// <summary>
    /// The web address of a port of a host
    /// </summary>
    /// <param name="host">The host</param>
    /// <param name="port">The port</param>
    /// <returns>The address</returns>
    private static string Url(string host, int port) => port == PanelPort ? $"http://{host}/" : $"http://{host}:{port}/";

    #endregion
}
