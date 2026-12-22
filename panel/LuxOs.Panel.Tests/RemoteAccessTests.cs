using LuxOs.Panel.RemoteAccess;

namespace LuxOs.Panel.Tests;

/// <summary>
/// The configuration of ddclient, the DNS providers of acme.sh, the commands of the certificate, the Caddyfile and the
/// gate that keeps the panel to the home network
/// </summary>
public sealed class RemoteAccessTests
{
    #region Public methods

    /// <summary>
    /// The configuration of ddclient finds the public address on the web, names the provider, quotes every value with
    /// its quotes and backslashes escaped, and ends with the public name
    /// </summary>
    [Fact]
    public void DdclientConfiguration()
    {
        DdnsProvider cloudflare = DdnsProvider.Of("cloudflare")!;

        string text = cloudflare.Configuration("music.example.org", new Dictionary<DdnsField, string>
        {
            [DdnsField.Login] = "token",
            [DdnsField.Password] = @"a'b\c",
            [DdnsField.Zone] = "example.org",
        });

        Assert.Equal(
            "# Lux OS dynamic DNS\ndaemon=300\nsyslog=yes\nssl=yes\nusev4=webv4\nwebv4=ipify-ipv4\nprotocol=cloudflare\n"
            + "login='token'\npassword='a\\'b\\\\c'\nzone='example.org'\nmusic.example.org\n",
            text);
    }

    /// <summary>
    /// The providers of ddclient are in the order of their names, each protocol once
    /// </summary>
    [Fact]
    public void DdnsProvidersAreSorted()
    {
        Assert.Equal(DdnsProvider.All.Select(provider => provider.Name).Order(StringComparer.OrdinalIgnoreCase), DdnsProvider.All.Select(provider => provider.Name));
        Assert.Equal(DdnsProvider.All.Count, DdnsProvider.All.Select(provider => provider.Protocol).Distinct().Count());
        Assert.DoesNotContain(DdnsProvider.All, provider => provider.Protocol == "nsupdate");
    }

    /// <summary>
    /// The listing of the DNS hooks of acme.sh gives each provider with its name and its sets of variables, the optional
    /// ones marked; a script without its description is left out
    /// </summary>
    [Fact]
    public void AcmeDnsProvidersParse()
    {
        const string listing = """
            ### dns_cf
            dns_cf_info='CloudFlare
            Site: CloudFlare.com
            Docs: github.com/acmesh-official/acme.sh/wiki/dnsapi#dns_cf
            Options:
             CF_Key API Key
             CF_Email Your account email
            OptionsAlt:
             CF_Token API Token
             CF_Account_ID Account ID
             CF_Zone_ID Zone ID. Optional.
            Issues: github.com/acmesh-official/acme.sh/issues/2741
            '
            ### dns_duckdns
            dns_duckdns_info='DuckDNS.org
            Site: www.DuckDNS.org
            Options:
             DuckDNS_Token API Token
            Author: RaidenII
            '
            ### dns_myapi
            """;

        IReadOnlyList<AcmeDnsProvider> providers = AcmeDnsProvider.Parse(listing);

        Assert.Equal(["CloudFlare", "DuckDNS.org"], providers.Select(provider => provider.Name));
        AcmeDnsProvider cloudflare = providers[0];
        Assert.Equal("dns_cf", cloudflare.Hook);
        Assert.Equal(2, cloudflare.Variants.Count);
        Assert.Equal([new AcmeVariable("CF_Key", "API Key", false), new AcmeVariable("CF_Email", "Your account email", false)], cloudflare.Variants[0]);
        Assert.True(cloudflare.Variants[1].Single(variable => variable.Name == "CF_Zone_ID").Optional);
        Assert.Equal([new AcmeVariable("DuckDNS_Token", "API Token", false)], Assert.Single(providers[1].Variants));
    }

    /// <summary>
    /// The certificate is an ECC key from Let's Encrypt, checked through the DNS hook with Caddy running, or on port 443
    /// with hooks that stop Caddy before the check and start it after
    /// </summary>
    [Fact]
    public void CertificateCommands()
    {
        IReadOnlyList<string> dns = Certificates.IssueArguments("/var/lib/lux/acme", "music.example.org", AcmeChallenge.Dns, "dns_cf");
        IReadOnlyList<string> alpn = Certificates.IssueArguments("/var/lib/lux/acme", "music.example.org", AcmeChallenge.TlsAlpn, null);
        IReadOnlyList<string> install = Certificates.InstallArguments("/var/lib/lux/acme", "music.example.org", "/var/lib/lux/caddy/certs");

        Assert.Equal(["--issue", "--home", "/var/lib/lux/acme", "--config-home", "/var/lib/lux/acme", "--server", "letsencrypt", "--keylength", "ec-256", "-d", "music.example.org", "--dns", "dns_cf"], dns);
        Assert.Equal(["--issue", "--home", "/var/lib/lux/acme", "--config-home", "/var/lib/lux/acme", "--server", "letsencrypt", "--keylength", "ec-256", "-d", "music.example.org",
            "--alpn", "--tlsport", "443", "--pre-hook", "docker stop caddy", "--post-hook", "docker start caddy"], alpn);
        Assert.Equal(["--install-cert", "--home", "/var/lib/lux/acme", "--config-home", "/var/lib/lux/acme", "--ecc", "-d", "music.example.org",
            "--key-file", "/var/lib/lux/caddy/certs/key.pem", "--fullchain-file", "/var/lib/lux/caddy/certs/fullchain.pem", "--reloadcmd", "docker restart caddy"], install);
    }

    /// <summary>
    /// A public name is a DNS name of at least two labels, without a scheme, a port, a path or a wildcard
    /// </summary>
    [Theory]
    [InlineData("music.example.org", true)]
    [InlineData("lux-1.home.example.co.uk", true)]
    [InlineData("example", false)]
    [InlineData("https://music.example.org", false)]
    [InlineData("music.example.org:443", false)]
    [InlineData("*.example.org", false)]
    [InlineData("-music.example.org", false)]
    [InlineData("music.example.org/x", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void PublicNames(string? domain, bool valid)
    {
        Assert.Equal(valid, Certificates.ValidDomain(domain));
    }

    /// <summary>
    /// The Caddyfile has no admin endpoint and no automatic HTTPS, so it never binds port 80; with a site it serves
    /// HTTPS on the public name with the certificate of acme.sh and leads to LuxDSP on the host
    /// </summary>
    [Fact]
    public void CaddyfileServesOnlyLuxDsp()
    {
        Assert.Equal("{\n\tadmin off\n\tauto_https off\n}\n", Caddyfile.Empty());
        Assert.Equal(
            "{\n\tadmin off\n\tauto_https off\n}\n\nhttps://music.example.org {\n\ttls /certs/fullchain.pem /certs/key.pem\n\treverse_proxy 127.0.0.1:8790\n}\n",
            Caddyfile.WithSite("music.example.org", 8790));
        Assert.Throws<ArgumentException>(() => Caddyfile.WithSite("music.example.org\n:80 {", 8790));
    }

    #endregion
}
