using System.Runtime.Versioning;
using System.Text;

namespace LuxOs.Installer.Network;

/// <summary>
/// A connection of NetworkManager in the keyfile format, as a file of <c>/etc/NetworkManager/system-connections</c>
/// </summary>
/// <param name="FileName">The name of the file</param>
/// <param name="Content">The text of the file</param>
public sealed record Keyfile(string FileName, string Content)
{
    #region Public methods

    /// <summary>
    /// The Ethernet connection, on any Ethernet port
    /// </summary>
    /// <param name="addressing">How it gets its address</param>
    /// <returns>The keyfile</returns>
    public static Keyfile Ethernet(Addressing addressing)
    {
        StringBuilder text = Connection("Ethernet", "ethernet");
        text.Append("\n[ethernet]\n");
        Ip(text, addressing);
        return new Keyfile("ethernet.nmconnection", text.ToString());
    }

    /// <summary>
    /// The Wi-Fi connection: WPA-PSK, which NetworkManager extends to WPA3 (SAE) when the card supports it, SAE alone for
    /// WPA3 only, or open; a hidden network is probed for by name
    /// </summary>
    /// <param name="network">The network</param>
    /// <returns>The keyfile</returns>
    public static Keyfile Wifi(WifiNetwork network)
    {
        StringBuilder text = Connection(network.Ssid, "wifi");
        text.Append("\n[wifi]\nmode=infrastructure\nssid=").Append(Ssid(network.Ssid)).Append('\n');
        if (network.Hidden)
            text.Append("hidden=true\n");
        if (network.Security != WifiSecurity.Open)
        {
            text.Append("\n[wifi-security]\nkey-mgmt=").Append(network.Security == WifiSecurity.Wpa3 ? "sae" : "wpa-psk")
                .Append("\npsk=").Append(Escape(network.Password!)).Append('\n');
        }
        Ip(text, network.Addressing);
        return new Keyfile("wifi.nmconnection", text.ToString());
    }

    /// <summary>
    /// Writes the file into a folder, readable by its owner only, as NetworkManager wants
    /// </summary>
    /// <param name="folder">The folder of the connections, created if missing</param>
    /// <param name="cancellationToken">Stops the writing</param>
    /// <returns>A task that completes when the file is written</returns>
    [UnsupportedOSPlatform("windows")]
    public async Task WriteAsync(string folder, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, this.FileName);
        await File.WriteAllTextAsync(path, this.Content, cancellationToken);
        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }

    #endregion

    #region Private methods

    /// <summary>
    /// The connection section, which starts every keyfile
    /// </summary>
    /// <param name="id">The name of the connection</param>
    /// <param name="type">The type of the connection</param>
    /// <returns>The text so far</returns>
    private static StringBuilder Connection(string id, string type) =>
        new StringBuilder()
            .Append("[connection]\n")
            .Append("id=").Append(Escape(id)).Append('\n')
            .Append("uuid=").Append(Guid.NewGuid().ToString("D")).Append('\n')
            .Append("type=").Append(type).Append('\n')
            .Append("autoconnect=true\n");

    /// <summary>
    /// Appends the IPv4 and IPv6 sections: IPv4 from DHCP or static, IPv6 automatic
    /// </summary>
    /// <param name="text">The text so far</param>
    /// <param name="addressing">How the connection gets its IPv4 address</param>
    private static void Ip(StringBuilder text, Addressing addressing)
    {
        text.Append("\n[ipv4]\n");
        if (addressing.Address is null)
        {
            text.Append("method=auto\n");
        }
        else
        {
            text.Append("method=manual\n").Append("address1=").Append(addressing.Address);
            if (addressing.Gateway is not null)
                text.Append(',').Append(addressing.Gateway);
            text.Append('\n');
            if (addressing.Dns.Count > 0)
                text.Append("dns=").AppendJoin(';', addressing.Dns).Append(";\n");
        }
        text.Append("\n[ipv6]\nmethod=auto\n");
    }

    /// <summary>
    /// A string value in the GLib key file syntax: the backslash and the control characters escaped, and a space at
    /// either end written as <c>\s</c>, which the parser would otherwise trim
    /// </summary>
    /// <param name="value">The value</param>
    /// <returns>The escaped value</returns>
    private static string Escape(string value)
    {
        StringBuilder escaped = new StringBuilder();
        for (int i = 0; i < value.Length; i++)
        {
            escaped.Append(value[i] switch
            {
                '\\' => @"\\",
                '\n' => @"\n",
                '\r' => @"\r",
                '\t' => @"\t",
                ' ' when i == 0 || i == value.Length - 1 => @"\s",
                char c => c.ToString(),
            });
        }
        return escaped.ToString();
    }

    /// <summary>
    /// The SSID as NetworkManager reads it: as a string when it is printable ASCII, otherwise, or when it could be read
    /// as a list of bytes (digits and semicolons), as the list of its UTF-8 bytes, each followed by a semicolon
    /// </summary>
    /// <param name="ssid">The SSID</param>
    /// <returns>The value of the key</returns>
    private static string Ssid(string ssid) =>
        ssid.All(c => c is >= ' ' and <= '~' and not ';') && !ssid.All(c => char.IsAsciiDigit(c) || c == ' ')
            ? Escape(ssid)
            : string.Concat(Encoding.UTF8.GetBytes(ssid).Select(b => $"{b};"));

    #endregion
}
