using System.Text.RegularExpressions;

namespace LuxOs.Panel.RemoteAccess;

/// <summary>
/// The certificate of the public name of the appliance with acme.sh of the host, from Let's Encrypt, with an ECDSA key:
/// its home and its account on the data of the appliance, the certificate and key installed where Caddy reads them, and
/// Caddy restarted at every renewal
/// </summary>
public static partial class Certificates
{
    #region Constants

    /// <summary>
    /// The container of Caddy, restarted at every renewal and stopped while a TLS-ALPN challenge holds port 443
    /// </summary>
    private const string CaddyContainer = "caddy";

    /// <summary>
    /// The file of the key, in the folder of the certificate of Caddy
    /// </summary>
    public const string KeyFile = "key.pem";

    /// <summary>
    /// The file of the certificate with its chain, in the folder of the certificate of Caddy
    /// </summary>
    public const string ChainFile = "fullchain.pem";

    /// <summary>
    /// The command of the host that runs acme.sh with the variables of the environment it reads from its standard input,
    /// one <c>NAME=value</c> a line, so that the secrets of a DNS provider never appear among its arguments; the code 2 of
    /// acme.sh, a certificate still valid that it skips, is a success
    /// </summary>
    public const string RunWithInput = """
        while IFS= read -r line; do [ -n "$line" ] && export "$line"; done
        acme.sh "$@"
        code=$?
        [ "$code" -eq 2 ] && exit 0
        exit "$code"
        """;

    #endregion

    #region Public methods

    /// <summary>
    /// The arguments of acme.sh that issue the certificate of a name, by the challenge chosen: DNS through the API of a
    /// provider, or TLS-ALPN on port 443 with Caddy stopped for the while. acme.sh keeps the hooks that stop and start
    /// Caddy with the certificate and runs them again at every renewal; it starts Caddy again also when the check fails
    /// </summary>
    /// <param name="home">The home of acme.sh</param>
    /// <param name="domain">The name</param>
    /// <param name="challenge">The challenge</param>
    /// <param name="dnsHook">The DNS hook, for the DNS challenge</param>
    /// <returns>The arguments</returns>
    public static IReadOnlyList<string> IssueArguments(string home, string domain, AcmeChallenge challenge, string? dnsHook) =>
    [
        "--issue",
        "--home", home,
        "--config-home", home,
        "--server", "letsencrypt",
        "--keylength", "ec-256",
        "-d", domain,
        .. challenge switch
        {
            AcmeChallenge.Dns => (string[])["--dns", dnsHook!],
            AcmeChallenge.TlsAlpn => ["--alpn", "--tlsport", "443", "--pre-hook", $"docker stop {CaddyContainer}", "--post-hook", $"docker start {CaddyContainer}"],
            _ => throw new ArgumentOutOfRangeException(nameof(challenge), challenge, null),
        },
    ];

    /// <summary>
    /// The arguments of acme.sh that install the certificate of a name where Caddy reads it and restart Caddy, now and
    /// at every renewal
    /// </summary>
    /// <param name="home">The home of acme.sh</param>
    /// <param name="domain">The name</param>
    /// <param name="folder">The folder of the certificate of Caddy on the host</param>
    /// <returns>The arguments</returns>
    public static IReadOnlyList<string> InstallArguments(string home, string domain, string folder) =>
    [
        "--install-cert",
        "--home", home,
        "--config-home", home,
        "--ecc",
        "-d", domain,
        "--key-file", Path.Combine(folder, KeyFile),
        "--fullchain-file", Path.Combine(folder, ChainFile),
        "--reloadcmd", $"docker restart {CaddyContainer}",
    ];

    /// <summary>
    /// Whether a text is a public DNS name the appliance can have a certificate for: labels of letters, digits and dashes,
    /// at least two
    /// </summary>
    /// <param name="domain">The text</param>
    /// <returns>Whether it is</returns>
    public static bool ValidDomain(string? domain) => domain is { Length: <= 253 } && DomainPattern().IsMatch(domain);

    #endregion

    #region Private methods

    /// <summary>
    /// A DNS name of at least two labels
    /// </summary>
    /// <returns>The expression</returns>
    [GeneratedRegex("^(?=.{1,253}$)([A-Za-z0-9]([A-Za-z0-9-]{0,61}[A-Za-z0-9])?\\.)+[A-Za-z]{2,63}$")]
    private static partial Regex DomainPattern();

    #endregion
}

/// <summary>
/// How Let's Encrypt checks that the appliance holds its public name
/// </summary>
public enum AcmeChallenge
{
    /// <summary>
    /// A record set through the API of the DNS provider
    /// </summary>
    Dns,

    /// <summary>
    /// A connection on port 443
    /// </summary>
    TlsAlpn,
}
