namespace LuxOs.Installer.Network;

/// <summary>
/// The Wi-Fi network to join
/// </summary>
/// <param name="Ssid">The name of the network</param>
/// <param name="Security">How the network is protected</param>
/// <param name="Password">The passphrase, or <see langword="null"/> for an open network</param>
/// <param name="Hidden">The network does not broadcast its name, so it is probed for by name</param>
/// <param name="Addressing">How the connection gets its address</param>
public sealed record WifiNetwork(string Ssid, WifiSecurity Security, string? Password, bool Hidden, Addressing Addressing);
