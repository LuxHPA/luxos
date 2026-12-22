namespace LuxOs.Installer.Network;

/// <summary>
/// The Wi-Fi network to join
/// </summary>
/// <param name="Ssid">The name of the network</param>
/// <param name="Password">The WPA passphrase, or <see langword="null"/> for an open network</param>
/// <param name="Addressing">How the connection gets its address</param>
public sealed record WifiNetwork(string Ssid, string? Password, Addressing Addressing);
