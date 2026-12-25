using System.Net;

namespace LuxOs.Panel.Network;

/// <summary>
/// The network of the host: its interfaces, the Wi-Fi networks in reach and the change of the settings of an interface
/// </summary>
public interface INetworkSettings
{
    #region Methods

    /// <summary>
    /// The Ethernet and Wi-Fi interfaces of the host, with their current state
    /// </summary>
    /// <param name="cancellation">Cancels the reading</param>
    /// <returns>The interfaces, by name</returns>
    Task<IReadOnlyList<HostInterface>> InterfacesAsync(CancellationToken cancellation);

    /// <summary>
    /// Looks for the Wi-Fi networks in reach of an interface
    /// </summary>
    /// <param name="interfaceName">The Wi-Fi interface</param>
    /// <param name="cancellation">Cancels the scan</param>
    /// <returns>The networks, the strongest first, one per name</returns>
    Task<IReadOnlyList<WifiNetwork>> ScanAsync(string interfaceName, CancellationToken cancellation);

    /// <summary>
    /// Gives an interface new settings and connects it with them; when it does not connect, it goes back to what it was.
    /// The other interfaces stay as they are
    /// </summary>
    /// <param name="change">The settings</param>
    /// <param name="cancellation">Cancels the wait for the connection</param>
    /// <returns>The IPv4 address the interface has once connected</returns>
    Task<IPAddress> ApplyAsync(NetworkChange change, CancellationToken cancellation);

    /// <summary>
    /// Disconnects a Wi-Fi interface and forgets its network
    /// </summary>
    /// <param name="interfaceName">The Wi-Fi interface</param>
    /// <returns>A task that completes when the interface has no network</returns>
    Task ForgetWifiAsync(string interfaceName);

    #endregion
}
