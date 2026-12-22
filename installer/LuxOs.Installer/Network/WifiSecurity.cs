namespace LuxOs.Installer.Network;

/// <summary>
/// How a Wi-Fi network is protected
/// </summary>
public enum WifiSecurity
{
    /// <summary>
    /// Open, without a password
    /// </summary>
    Open,

    /// <summary>
    /// WPA2-Personal, WPA3-Personal or the transition between them, whichever the network offers: NetworkManager adds
    /// SAE to a WPA-PSK connection when the Wi-Fi card supports it
    /// </summary>
    Auto,

    /// <summary>
    /// WPA3-Personal only (SAE), with protected management frames required
    /// </summary>
    Wpa3,
}
