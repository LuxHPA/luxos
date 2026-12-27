using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace LuxOs.Network;

/// <summary>
/// The network file of the stick and of the Raspberry Pi card, <c>network.txt</c>: <c>key = value</c> lines under the sections <c>[wifi]</c> and
/// <c>[ethernet]</c>, with <c>#</c> comments. A value between double quotes keeps the spaces at its ends; an empty
/// value is the same as a missing key. The keys:
/// <list type="bullet">
/// <item><c>ssid</c>, <c>password</c> (<c>[wifi]</c> only): the network and its passphrase, none for an open network;</item>
/// <item><c>security</c> (<c>[wifi]</c> only): <c>auto</c>, the default with a password, for WPA2, WPA3 and the transition
/// between them; <c>wpa3</c> for WPA3 only; <c>open</c>, the default without a password;</item>
/// <item><c>hidden</c> (<c>[wifi]</c> only): <c>yes</c> for a network that does not broadcast its name, <c>no</c> by default;</item>
/// <item><c>address</c>: <c>dhcp</c>, the default, or a static IPv4 address with its prefix, as <c>192.168.1.50/24</c>;</item>
/// <item><c>gateway</c>, <c>dns</c>: with a static address, the gateway and the DNS servers, separated by commas.</item>
/// </list>
/// </summary>
public static class NetworkFile
{
    #region Constants

    /// <summary>
    /// The value of <c>address</c> for DHCP
    /// </summary>
    private const string DhcpValue = "dhcp";

    #endregion

    #region Static fields

    /// <summary>
    /// The keys of each section
    /// </summary>
    private static readonly Dictionary<string, string[]> s_keys = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
    {
        ["wifi"] = ["ssid", "password", "security", "hidden", "address", "gateway", "dns"],
        ["ethernet"] = ["address", "gateway", "dns"],
    };

    #endregion

    #region Public methods

    /// <summary>
    /// Reads the network file; without the file the network is the Ethernet with DHCP
    /// </summary>
    /// <param name="path">The file</param>
    /// <returns>The network</returns>
    /// <exception cref="NetworkFileException">A line is wrong</exception>
    public static NetworkSettings Read(string path)
    {
        if (!File.Exists(path))
            return NetworkSettings.Default;
        using StreamReader reader = new StreamReader(path, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return Parse(reader);
    }

    /// <summary>
    /// Parses a network file
    /// </summary>
    /// <param name="reader">The text of the file</param>
    /// <returns>The network</returns>
    /// <exception cref="NetworkFileException">A line is wrong</exception>
    public static NetworkSettings Parse(TextReader reader)
    {
        Dictionary<string, Section> sections = new Dictionary<string, Section>(StringComparer.OrdinalIgnoreCase);
        Section? section = null;
        int number = 0;
        while (reader.ReadLine() is string line)
        {
            number++;
            string text = line.Trim();
            if (text.Length == 0 || text.StartsWith('#'))
                continue;

            if (text.StartsWith('[') && text.EndsWith(']'))
            {
                string name = text[1..^1].Trim();
                if (!s_keys.ContainsKey(name))
                    throw new NetworkFileException(number, $"unknown section [{name}]; the sections are [wifi] and [ethernet]");
                if (sections.ContainsKey(name))
                    throw new NetworkFileException(number, $"section [{name}] is repeated");
                section = new Section(name, number);
                sections.Add(name, section);
                continue;
            }

            int equals = text.IndexOf('=');
            if (equals < 0)
                throw new NetworkFileException(number, "expected key = value");
            if (section is null)
                throw new NetworkFileException(number, "key outside a section; start with [wifi] or [ethernet]");
            string key = text[..equals].Trim().ToLowerInvariant();
            if (!s_keys[section.Name].Contains(key))
                throw new NetworkFileException(number, $"unknown key \"{key}\" in [{section.Name}]; the keys are {string.Join(", ", s_keys[section.Name])}");
            if (section.Values.ContainsKey(key))
                throw new NetworkFileException(number, $"key \"{key}\" is repeated");
            string value = text[(equals + 1)..].Trim();
            if (value.Length >= 2 && value.StartsWith('"') && value.EndsWith('"'))
                value = value[1..^1];
            if (value.Length > 0)
                section.Values.Add(key, (value, number));
        }

        return new NetworkSettings(
            sections.TryGetValue("ethernet", out Section? ethernet) ? ethernet.Addressing() : Addressing.Dhcp,
            sections.TryGetValue("wifi", out Section? wifi) ? wifi.Wifi() : null);
    }

    #endregion

    #region Private methods

    /// <summary>
    /// An IPv4 address of a line
    /// </summary>
    /// <param name="text">The address</param>
    /// <param name="line">The number of the line</param>
    /// <returns>The address</returns>
    private static IPAddress Ipv4(string text, int line) =>
        IPAddress.TryParse(text, out IPAddress? address) && address.AddressFamily == AddressFamily.InterNetwork && text.Count(c => c == '.') == 3
            ? address
            : throw new NetworkFileException(line, $"\"{text}\" is not an IPv4 address");

    #endregion

    #region Nested types

    /// <summary>
    /// A section of the file, with its values and the lines they are on
    /// </summary>
    /// <param name="Name">The name of the section</param>
    /// <param name="Line">The line of its header</param>
    private sealed record Section(string Name, int Line)
    {
        /// <summary>
        /// The values that are not empty, by key in lower case
        /// </summary>
        public Dictionary<string, (string Value, int Line)> Values { get; } = [];

        /// <summary>
        /// The Wi-Fi network of the section, if it names one
        /// </summary>
        /// <returns>The network, or <see langword="null"/> when the section has no key</returns>
        public WifiNetwork? Wifi()
        {
            if (this.Values.Count == 0)
                return null;
            if (!this.Values.TryGetValue("ssid", out (string Value, int Line) ssid))
                throw new NetworkFileException(this.Line, "[wifi] requires the ssid of the network");
            if (Encoding.UTF8.GetByteCount(ssid.Value) > 32)
                throw new NetworkFileException(ssid.Line, "the ssid is longer than 32 bytes");

            (string Value, int Line)? password = this.Values.TryGetValue("password", out (string Value, int Line) passwordEntry) ? passwordEntry : null;
            WifiSecurity security = password is null ? WifiSecurity.Open : WifiSecurity.Auto;
            int securityLine = password?.Line ?? this.Line;
            if (this.Values.TryGetValue("security", out (string Value, int Line) securityEntry))
            {
                security = securityEntry.Value.ToLowerInvariant() switch
                {
                    "auto" => WifiSecurity.Auto,
                    "wpa3" => WifiSecurity.Wpa3,
                    "open" => WifiSecurity.Open,
                    _ => throw new NetworkFileException(securityEntry.Line, $"unknown security \"{securityEntry.Value}\"; the values are auto, wpa3 and open"),
                };
                securityLine = securityEntry.Line;
            }

            if (security == WifiSecurity.Open && password is not null)
                throw new NetworkFileException(securityLine, "an open network does not use a password");
            if (security != WifiSecurity.Open)
            {
                if (password is not { } entry)
                    throw new NetworkFileException(securityLine, $"security {security.ToString().ToLowerInvariant()} requires the network password");
                bool passphrase = entry.Value.Length is >= 8 and <= 63 && entry.Value.All(c => c is >= ' ' and <= '~');
                bool hexKey = security == WifiSecurity.Auto && entry.Value.Length == 64 && entry.Value.All(char.IsAsciiHexDigit);
                if (!passphrase && !hexKey)
                    throw new NetworkFileException(entry.Line, "the password must have 8 to 63 printable ASCII characters");
            }

            bool hidden = false;
            if (this.Values.TryGetValue("hidden", out (string Value, int Line) hiddenEntry))
            {
                hidden = hiddenEntry.Value.ToLowerInvariant() switch
                {
                    "yes" => true,
                    "no" => false,
                    _ => throw new NetworkFileException(hiddenEntry.Line, $"hidden is \"{hiddenEntry.Value}\"; the values are yes and no"),
                };
            }
            return new WifiNetwork(ssid.Value, security, password?.Value, hidden, this.Addressing());
        }

        /// <summary>
        /// How the connection of the section gets its address
        /// </summary>
        /// <returns>The addressing</returns>
        public Addressing Addressing()
        {
            (string Value, int Line) address = this.Values.GetValueOrDefault("address", (DhcpValue, this.Line));
            if (string.Equals(address.Value, DhcpValue, StringComparison.OrdinalIgnoreCase))
            {
                foreach (string key in new[] { "gateway", "dns" }.Where(this.Values.ContainsKey))
                    throw new NetworkFileException(this.Values[key].Line, $"{key} requires a static address");
                return Network.Addressing.Dhcp;
            }

            string[] parts = address.Value.Split('/');
            if (parts.Length != 2 || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int prefix) || prefix is < 1 or > 32)
                throw new NetworkFileException(address.Line, $"\"{address.Value}\" is neither dhcp nor an address with its prefix length, such as 192.168.1.50/24");
            return new Addressing(
                new StaticAddress(Ipv4(parts[0], address.Line), prefix),
                this.Values.TryGetValue("gateway", out (string Value, int Line) gateway) ? Ipv4(gateway.Value, gateway.Line) : null,
                this.Values.TryGetValue("dns", out (string Value, int Line) dns)
                    ? dns.Value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(server => Ipv4(server, dns.Line)).ToList()
                    : []);
        }
    }

    #endregion
}
