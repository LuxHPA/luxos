using System.Text;

namespace LuxOs.Panel.RemoteAccess;

/// <summary>
/// A dynamic DNS provider by the ddclient protocol that updates it, with the settings the protocol needs
/// </summary>
/// <param name="Protocol">The protocol of ddclient, as <c>dyndns2</c></param>
/// <param name="Name">The name of the provider</param>
/// <param name="Fields">The settings of ddclient the protocol needs, besides the host name</param>
public sealed record DdnsProvider(string Protocol, string Name, IReadOnlyList<DdnsField> Fields)
{
    #region Static fields

    /// <summary>
    /// A user and a password
    /// </summary>
    private static readonly DdnsField[] s_account = [DdnsField.Login, DdnsField.Password];

    /// <summary>
    /// A password or token alone
    /// </summary>
    private static readonly DdnsField[] s_token = [DdnsField.Password];

    #endregion

    #region Public methods

    /// <summary>
    /// A provider by its protocol
    /// </summary>
    /// <param name="protocol">The protocol</param>
    /// <returns>The provider, none for a protocol not offered</returns>
    public static DdnsProvider? Of(string? protocol) => All.FirstOrDefault(provider => provider.Protocol == protocol);

    /// <summary>
    /// The configuration of ddclient that keeps a host name pointed at the public IPv4 address of the appliance, read
    /// from ipify every five minutes
    /// </summary>
    /// <param name="hostName">The host name</param>
    /// <param name="values">The values of the fields of the provider</param>
    /// <returns>The text of <c>ddclient.conf</c></returns>
    public string Configuration(string hostName, IReadOnlyDictionary<DdnsField, string> values)
    {
        StringBuilder text = new StringBuilder();
        text.Append("# Lux OS dynamic DNS\n");
        text.Append("daemon=300\n");
        text.Append("syslog=yes\n");
        text.Append("ssl=yes\n");
        text.Append("usev4=webv4\n");
        text.Append("webv4=ipify-ipv4\n");
        text.Append($"protocol={this.Protocol}\n");
        foreach (DdnsField field in this.Fields)
            text.Append($"{Key(field)}={Quoted(values[field])}\n");
        text.Append($"{hostName}\n");
        return text.ToString();
    }

    #endregion

    #region Private methods

    /// <summary>
    /// The setting of ddclient of a field
    /// </summary>
    /// <param name="field">The field</param>
    /// <returns>The setting</returns>
    private static string Key(DdnsField field) => field.ToString().ToLowerInvariant();

    /// <summary>
    /// A value between single quotes, with its quotes and backslashes escaped, as ddclient reads it
    /// </summary>
    /// <param name="value">The value</param>
    /// <returns>The quoted value</returns>
    private static string Quoted(string value) => $"'{value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("'", "\\'", StringComparison.Ordinal)}'";

    #endregion

    #region Properties

    /// <summary>
    /// The providers of ddclient 3.11, but the one that needs a key file of its own (nsupdate), in the order of their
    /// names
    /// </summary>
    public static IReadOnlyList<DdnsProvider> All { get; } = new DdnsProvider[]
    {
        new("1984", "1984 Hosting", s_token),
        new("changeip", "ChangeIP", s_account),
        new("cloudflare", "Cloudflare", [DdnsField.Login, DdnsField.Password, DdnsField.Zone]),
        new("cloudns", "ClouDNS", [DdnsField.DynUrl]),
        new("digitalocean", "DigitalOcean", [DdnsField.Password, DdnsField.Zone]),
        new("dinahosting", "Dinahosting", s_account),
        new("dnsexit2", "DNSExit", s_token),
        new("dnsmadeeasy", "DNS Made Easy", s_account),
        new("domeneshop", "Domeneshop", s_account),
        new("dondominio", "DonDominio", s_account),
        new("duckdns", "Duck DNS", s_token),
        new("dyndns2", "Dyn", s_account),
        new("easydns", "easyDNS", s_account),
        new("enom", "Enom", s_account),
        new("freedns", "FreeDNS", s_account),
        new("freemyip", "freemyip", s_token),
        new("gandi", "Gandi", [DdnsField.Password, DdnsField.Zone]),
        new("godaddy", "GoDaddy", [DdnsField.Login, DdnsField.Password, DdnsField.Zone]),
        new("hetzner", "Hetzner", [DdnsField.Password, DdnsField.Zone]),
        new("infomaniak", "Infomaniak", s_account),
        new("keysystems", "Key-Systems", s_token),
        new("mythicdyn", "Mythic Beasts", s_account),
        new("namecheap", "Namecheap", s_account),
        new("nfsn", "NearlyFreeSpeech.NET", [DdnsField.Login, DdnsField.Password, DdnsField.Zone]),
        new("njalla", "Njalla", s_token),
        new("noip", "No-IP", s_account),
        new("ovh", "OVH", s_account),
        new("porkbun", "Porkbun", [DdnsField.ApiKey, DdnsField.SecretApiKey]),
        new("regfishde", "Regfish", s_token),
        new("sitelutions", "Sitelutions", s_account),
        new("woima", "Woima", s_account),
        new("yandex", "Yandex", s_account),
        new("zoneedit1", "ZoneEdit", s_account),
    }.OrderBy(provider => provider.Name, StringComparer.OrdinalIgnoreCase).ToList();

    #endregion
}

/// <summary>
/// A setting of ddclient for a provider, named as ddclient names it in lower case
/// </summary>
public enum DdnsField
{
    /// <summary>
    /// The user, or the e-mail of the account
    /// </summary>
    Login,

    /// <summary>
    /// The password, key or token
    /// </summary>
    Password,

    /// <summary>
    /// The DNS zone of the host name
    /// </summary>
    Zone,

    /// <summary>
    /// The API key
    /// </summary>
    ApiKey,

    /// <summary>
    /// The secret API key
    /// </summary>
    SecretApiKey,

    /// <summary>
    /// The update address the provider gives
    /// </summary>
    DynUrl,
}
