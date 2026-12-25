using System.Runtime.Versioning;

namespace LuxOs.Network;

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

    /// <summary>
    /// Writes the connections of the settings into a folder
    /// </summary>
    /// <param name="folder">The folder of the connections, created if missing</param>
    /// <param name="cancellationToken">Stops the writing</param>
    /// <returns>A task that completes when the connections are written</returns>
    [UnsupportedOSPlatform("windows")]
    public async Task WriteAsync(string folder, CancellationToken cancellationToken)
    {
        foreach (Keyfile keyfile in this.Keyfiles())
            await keyfile.WriteAsync(folder, cancellationToken);
    }

    #endregion

    #region Properties

    /// <summary>
    /// The network without a file: the Ethernet with DHCP
    /// </summary>
    public static NetworkSettings Default { get; } = new NetworkSettings(Addressing.Dhcp, null);

    #endregion
}
