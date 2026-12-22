using LuxOs.Panel.Catalog;

namespace LuxOs.Panel.Operations;

/// <summary>
/// The state of a service of the catalog on the appliance
/// </summary>
/// <param name="Entry">The service</param>
/// <param name="State">Its state</param>
/// <param name="Version">The version it runs, or the tag of its image when the tag is no version; <see langword="null"/> when not installed</param>
/// <param name="ContainerId">The id of its container, for a service in a container</param>
public sealed record ServiceStatus(CatalogEntry Entry, ServiceState State, string? Version, string? ContainerId)
{
    #region Properties

    /// <summary>
    /// Whether the service is installed
    /// </summary>
    public bool Installed => this.State is not ServiceState.NotInstalled and not ServiceState.Unknown;

    #endregion
}

/// <summary>
/// The state of a service
/// </summary>
public enum ServiceState
{
    /// <summary>
    /// The panel cannot tell, as with Docker out of reach
    /// </summary>
    Unknown,

    /// <summary>
    /// The service is not installed
    /// </summary>
    NotInstalled,

    /// <summary>
    /// The service runs
    /// </summary>
    Running,

    /// <summary>
    /// The service is starting or restarting
    /// </summary>
    Starting,

    /// <summary>
    /// The service is installed and does not run
    /// </summary>
    Stopped,

    /// <summary>
    /// The service is installed on a host without a service manager the panel reaches
    /// </summary>
    Unmanaged,
}
