using System.Net;

namespace LuxOs.Installer.Network;

/// <summary>
/// A static IPv4 address with the length of its network prefix
/// </summary>
/// <param name="Address">The address</param>
/// <param name="PrefixLength">The length of the prefix, as 24 for 255.255.255.0</param>
public sealed record StaticAddress(IPAddress Address, int PrefixLength)
{
    /// <inheritdoc />
    public override string ToString() => $"{this.Address}/{this.PrefixLength}";
}
