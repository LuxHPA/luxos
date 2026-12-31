namespace LuxOs.Panel.Catalog;

/// <summary>
/// The services of the appliance
/// </summary>
public enum ServiceId
{
    /// <summary>
    /// LuxDSP, in a container
    /// </summary>
    LuxDsp,

    /// <summary>
    /// LuxPlayer, native on the host
    /// </summary>
    LuxPlayer,

    /// <summary>
    /// LuxController, in a container
    /// </summary>
    LuxController,

    /// <summary>
    /// Lyrion Music Server, in a container
    /// </summary>
    Lms,

    /// <summary>
    /// Roon Server, in a container
    /// </summary>
    Roon,

    /// <summary>
    /// Navidrome, in a container
    /// </summary>
    Navidrome,

    /// <summary>
    /// Jellyfin, in a container
    /// </summary>
    Jellyfin,

    /// <summary>
    /// Plex Media Server, in a container
    /// </summary>
    Plex,

    /// <summary>
    /// Caddy, the entrance from outside the home network, in a container
    /// </summary>
    Caddy,

    /// <summary>
    /// This panel, in a container
    /// </summary>
    Panel,
}
