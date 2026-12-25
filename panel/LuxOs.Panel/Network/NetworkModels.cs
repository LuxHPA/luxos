using System.Net;

namespace LuxOs.Panel.Network;

/// <summary>
/// A network interface of the host
/// </summary>
/// <param name="Interface">Its name, as <c>enp3s0</c></param>
/// <param name="Kind">Cable or Wi-Fi</param>
/// <param name="Connected">Whether it is connected</param>
/// <param name="Addressing">How it takes its address, when connected</param>
/// <param name="Addresses">Its IPv4 addresses, with their prefix length</param>
/// <param name="Gateway">Its IPv4 gateway</param>
/// <param name="Dns">Its IPv4 name servers</param>
/// <param name="Wifi">The Wi-Fi network it is connected to</param>
/// <param name="Model">The maker and model of the card, or <see langword="null"/> for one built into the board, which has none</param>
public sealed record HostInterface(
    string Interface,
    NetworkKind Kind,
    bool Connected,
    Addressing? Addressing,
    IReadOnlyList<InterfaceAddress> Addresses,
    IPAddress? Gateway,
    IReadOnlyList<IPAddress> Dns,
    WifiNetwork? Wifi,
    string? Model);

/// <summary>
/// The kind of a network interface
/// </summary>
public enum NetworkKind
{
    /// <summary>
    /// Ethernet
    /// </summary>
    Ethernet,

    /// <summary>
    /// Wi-Fi
    /// </summary>
    WiFi,
}

/// <summary>
/// How an interface takes its IPv4 address
/// </summary>
public enum Addressing
{
    /// <summary>
    /// From the DHCP server of the network
    /// </summary>
    Automatic,

    /// <summary>
    /// A static address
    /// </summary>
    Static,
}

/// <summary>
/// An IPv4 address with the prefix length of its network
/// </summary>
/// <param name="Address">The address</param>
/// <param name="PrefixLength">The prefix length, 0 to 32</param>
public sealed record InterfaceAddress(IPAddress Address, int PrefixLength)
{
    #region Public methods

    /// <inheritdoc />
    public override string ToString() => $"{this.Address}/{this.PrefixLength}";

    #endregion
}

/// <summary>
/// A Wi-Fi network in reach
/// </summary>
/// <param name="Ssid">Its name</param>
/// <param name="Strength">The strength of its signal, 0 to 100</param>
/// <param name="Security">How it is secured</param>
public sealed record WifiNetwork(string Ssid, int Strength, WifiSecurity Security);

/// <summary>
/// How a Wi-Fi network is secured
/// </summary>
public enum WifiSecurity
{
    /// <summary>
    /// Open, with no password
    /// </summary>
    Open,

    /// <summary>
    /// A password with WPA or WPA2, WPA3 too on a network that takes both
    /// </summary>
    Wpa,

    /// <summary>
    /// A password with WPA3 alone
    /// </summary>
    Wpa3,
}

/// <summary>
/// The settings an interface is to take
/// </summary>
/// <param name="Interface">The interface</param>
/// <param name="Kind">Its kind</param>
/// <param name="Ssid">The Wi-Fi network to join, for Wi-Fi</param>
/// <param name="Password">The password of the Wi-Fi network, for a secured one; <see langword="null"/> keeps the one saved for the network, in use on any interface</param>
/// <param name="Security">How the Wi-Fi network is secured</param>
/// <param name="Hidden">Whether the Wi-Fi network hides its name, so the interface looks for it by name</param>
/// <param name="Static">The static address, or <see langword="null"/> to take it from DHCP</param>
public sealed record NetworkChange(string Interface, NetworkKind Kind, string? Ssid, string? Password, WifiSecurity Security, bool Hidden, StaticAddressing? Static);

/// <summary>
/// A static IPv4 setting
/// </summary>
/// <param name="Address">The address with its prefix length</param>
/// <param name="Gateway">The gateway, in the network of the address</param>
/// <param name="Dns">The name servers</param>
public sealed record StaticAddressing(InterfaceAddress Address, IPAddress Gateway, IReadOnlyList<IPAddress> Dns)
{
    #region Public methods

    /// <summary>
    /// Reads a static setting as typed: the address, the prefix length, the gateway and the name servers separated by
    /// commas or spaces
    /// </summary>
    /// <param name="address">The address</param>
    /// <param name="prefixLength">The prefix length</param>
    /// <param name="gateway">The gateway</param>
    /// <param name="dns">The name servers</param>
    /// <returns>The setting, or <see langword="null"/> when a part is not a valid IPv4 value or the gateway lies outside the network</returns>
    public static StaticAddressing? Parse(string? address, int? prefixLength, string? gateway, string? dns)
    {
        if (!TryParseIPv4(address, out IPAddress? host) || prefixLength is not (>= 1 and <= 32) || !TryParseIPv4(gateway, out IPAddress? router))
            return null;

        List<IPAddress> servers = [];
        foreach (string server in (dns ?? string.Empty).Split([',', ' ', ';'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (!TryParseIPv4(server, out IPAddress? parsed))
                return null;
            servers.Add(parsed);
        }

        IPNetwork network = new IPNetwork(Mask(host, prefixLength.Value), prefixLength.Value);
        return network.Contains(router) && !host.Equals(router)
            ? new StaticAddressing(new InterfaceAddress(host, prefixLength.Value), router, servers)
            : null;
    }

    #endregion

    #region Private methods

    /// <summary>
    /// Reads a dotted IPv4 address, all four parts written
    /// </summary>
    /// <param name="text">The text</param>
    /// <param name="address">The address</param>
    /// <returns>Whether the text is one</returns>
    private static bool TryParseIPv4(string? text, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out IPAddress? address)
    {
        address = null;
        string trimmed = text?.Trim() ?? string.Empty;
        return trimmed.Split('.').Length == 4
            && IPAddress.TryParse(trimmed, out address)
            && address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork;
    }

    /// <summary>
    /// The network address of an address
    /// </summary>
    /// <param name="address">The address</param>
    /// <param name="prefixLength">The prefix length</param>
    /// <returns>The address with its host bits cleared</returns>
    private static IPAddress Mask(IPAddress address, int prefixLength)
    {
        byte[] bytes = address.GetAddressBytes();
        for (int bit = prefixLength; bit < 32; bit++)
            bytes[bit / 8] &= (byte)~(0x80 >> (bit % 8));
        return new IPAddress(bytes);
    }

    #endregion
}
