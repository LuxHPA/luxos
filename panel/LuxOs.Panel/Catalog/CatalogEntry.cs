namespace LuxOs.Panel.Catalog;

/// <summary>
/// A service of the catalog
/// </summary>
/// <param name="Id">The service</param>
/// <param name="Name">Its product name</param>
/// <param name="Removable">Whether it can be uninstalled</param>
/// <param name="MediaServer">Whether it is a media server, of which one at a time is installed</param>
/// <param name="WebPort">The port of its web interface on the host, if it has one</param>
/// <param name="Update">How it moves to a new version</param>
/// <param name="Container">Its container, or <see langword="null"/> for a native service</param>
public sealed record CatalogEntry(
    ServiceId Id,
    string Name,
    bool Removable,
    bool MediaServer,
    int? WebPort,
    UpdatePolicy Update,
    ContainerBlueprint? Container);
