using System.Net;

namespace LuxOs.Installer.Network;

/// <summary>
/// How a connection gets its IPv4 address: DHCP, or a static address with the gateway and the DNS servers
/// </summary>
/// <param name="Address">The static address, or <see langword="null"/> for DHCP</param>
/// <param name="Gateway">The gateway of the static address</param>
/// <param name="Dns">The DNS servers of the static address</param>
public sealed record Addressing(StaticAddress? Address, IPAddress? Gateway, IReadOnlyList<IPAddress> Dns)
{
    /// <summary>
    /// An address from DHCP
    /// </summary>
    public static Addressing Dhcp { get; } = new Addressing(null, null, []);
}
