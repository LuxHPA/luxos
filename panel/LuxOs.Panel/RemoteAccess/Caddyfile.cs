namespace LuxOs.Panel.RemoteAccess;

/// <summary>
/// The Caddyfile of Caddy: no admin endpoint and no automatic HTTPS, and with remote access one site, on port 443 only,
/// that serves the public name with the certificate of acme.sh and leads to LuxDSP; nothing else of the appliance is
/// reachable through it. The site is always written with its scheme, since a bare address would take port 80, the
/// port of the panel
/// </summary>
public static class Caddyfile
{
    #region Constants

    /// <summary>
    /// The folder of the certificate inside the container of Caddy
    /// </summary>
    public const string CertificateFolder = "/certs";

    /// <summary>
    /// The global options of every Caddyfile
    /// </summary>
    private const string GlobalOptions = """
        {
        	admin off
        	auto_https off
        }

        """;

    #endregion

    #region Public methods

    /// <summary>
    /// The Caddyfile with no site, which listens on no port
    /// </summary>
    /// <returns>The text</returns>
    public static string Empty() => GlobalOptions;

    /// <summary>
    /// The Caddyfile with the site of the public name, which leads to LuxDSP on the host
    /// </summary>
    /// <param name="domain">The public name, a valid DNS name</param>
    /// <param name="luxDspPort">The port of LuxDSP on the host</param>
    /// <returns>The text</returns>
    public static string WithSite(string domain, int luxDspPort)
    {
        if (!Certificates.ValidDomain(domain))
            throw new ArgumentException($"{domain} is not a DNS name", nameof(domain));
        return GlobalOptions + $$"""

            https://{{domain}} {
            	tls {{CertificateFolder}}/{{Certificates.ChainFile}} {{CertificateFolder}}/{{Certificates.KeyFile}}
            	reverse_proxy 127.0.0.1:{{luxDspPort}}
            }

            """;
    }

    #endregion
}
