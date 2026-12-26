using LuxHPA.Web.Hosting;
using LuxOs.Panel.Configuration;
using LuxOs.Panel.RemoteAccess;

namespace LuxOs.Panel.Catalog;

/// <summary>
/// Caddy, the entrance from outside the home network to LuxDSP, on port 443 only: port 80 is the panel's. Every layout
/// installs it. Its Caddyfile lives in its data; until remote access publishes a site there, Caddy runs with no site and
/// listens on no port
/// </summary>
/// <param name="options">The settings of the panel</param>
public sealed class CaddyBlueprint(PanelOptions options) : ContainerBlueprint(options, "caddy")
{
    #region Public methods

    /// <inheritdoc />
    public override void Prepare()
    {
        Directory.CreateDirectory(this.ConfigFolder);
        Directory.CreateDirectory(Path.Combine(this.DataFolder, "data"));
        Directory.CreateDirectory(Path.Combine(this.DataFolder, "state"));
        Directory.CreateDirectory(this.CertificateFolder);
        if (!File.Exists(this.CaddyfilePath))
            DataFile.WriteText(this.CaddyfilePath, Caddyfile.Empty());
    }

    #endregion

    #region Protected methods

    /// <inheritdoc />
    protected override IReadOnlyDictionary<string, string> Environment() => new Dictionary<string, string>();

    /// <inheritdoc />
    protected override IEnumerable<string> Binds() =>
    [
        $"{this.ConfigFolder}:/etc/caddy:ro",
        $"{Path.Combine(this.DataFolder, "data")}:/data",
        $"{Path.Combine(this.DataFolder, "state")}:/config",
        $"{this.CertificateFolder}:{Caddyfile.CertificateFolder}:ro",
    ];

    #endregion

    #region Properties

    /// <inheritdoc />
    public override string Repository => "caddy";

    /// <inheritdoc />
    public override string ContainerName => "caddy";

    /// <summary>
    /// The Caddyfile on the host
    /// </summary>
    public string CaddyfilePath => Path.Combine(this.ConfigFolder, "Caddyfile");

    /// <summary>
    /// The folder of the certificate of the public name on the host, where acme.sh installs it
    /// </summary>
    public string CertificateFolder => Path.Combine(this.DataFolder, "certs");

    /// <summary>
    /// The folder of the Caddyfile
    /// </summary>
    private string ConfigFolder => Path.Combine(this.DataFolder, "config");

    #endregion
}
