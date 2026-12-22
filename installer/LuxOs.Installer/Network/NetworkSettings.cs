namespace LuxOs.Installer.Network;

/// <summary>
/// The network of the network file: the Ethernet, always on, and the Wi-Fi network, if any
/// </summary>
/// <param name="Ethernet">How the Ethernet connection gets its address</param>
/// <param name="Wifi">The Wi-Fi network, or <see langword="null"/></param>
public sealed record NetworkSettings(Addressing Ethernet, WifiNetwork? Wifi)
{
    #region Public methods

    /// <summary>
    /// The NetworkManager connections of the settings, each with a new UUID
    /// </summary>
    /// <returns>The Ethernet connection, then the Wi-Fi one, if any</returns>
    public IReadOnlyList<Keyfile> Keyfiles()
    {
        List<Keyfile> keyfiles = [Keyfile.Ethernet(this.Ethernet)];
        if (this.Wifi is not null)
            keyfiles.Add(Keyfile.Wifi(this.Wifi));
        return keyfiles;
    }

    #endregion

    #region Properties

    /// <summary>
    /// The network without a file: the Ethernet with DHCP
    /// </summary>
    public static NetworkSettings Default { get; } = new NetworkSettings(Addressing.Dhcp, null);

    #endregion
}
