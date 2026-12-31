using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using LuxHPA.Web.Hosting;
using LuxOs.Panel.Catalog;
using LuxOs.Panel.Configuration;
using LuxOs.Panel.Operations;
using LuxOs.Panel.Player;
using Microsoft.Extensions.Options;

namespace LuxOs.Panel.RemoteAccess;

/// <summary>
/// The remote access to LuxDSP: a public name kept pointed at the appliance by a dynamic DNS provider, its certificate,
/// and Caddy serving it on port 443 in front of LuxDSP. Its settings, secrets included, are a file of the data of the
/// appliance readable by root only
/// </summary>
public sealed class RemoteAccessService
{
    #region Static fields

    /// <summary>
    /// The service that answers the public IPv4 address it is reached from, as ddclient reads it
    /// </summary>
    private static readonly Uri s_publicAddress = new Uri("https://api.ipify.org/");

    #endregion

    #region Fields

    /// <summary>
    /// The tools of the host
    /// </summary>
    private readonly IRemoteHost _host;

    /// <summary>
    /// The operations on the services
    /// </summary>
    private readonly ServiceOperations _operations;

    /// <summary>
    /// The state of the services
    /// </summary>
    private readonly ServiceBoard _board;

    /// <summary>
    /// The blueprint of Caddy
    /// </summary>
    private readonly CaddyBlueprint _caddy;

    /// <summary>
    /// The client of the web
    /// </summary>
    private readonly HttpClient _web;

    /// <summary>
    /// The settings of the panel
    /// </summary>
    private readonly PanelOptions _options;

    /// <summary>
    /// The file of the settings
    /// </summary>
    private readonly string _file;

    /// <summary>
    /// Lets one change of the remote access run at a time
    /// </summary>
    private readonly SemaphoreSlim _changing = new SemaphoreSlim(1, 1);

    #endregion

    #region Constructor

    /// <summary>
    /// Creates the remote access
    /// </summary>
    /// <param name="host">The tools of the host</param>
    /// <param name="operations">The operations on the services</param>
    /// <param name="board">The state of the services</param>
    /// <param name="catalog">The catalog of the services</param>
    /// <param name="web">The client of the web</param>
    /// <param name="options">The settings of the panel</param>
    public RemoteAccessService(IRemoteHost host, ServiceOperations operations, ServiceBoard board, ServiceCatalog catalog, HttpClient web, IOptions<PanelOptions> options)
    {
        this._host = host;
        this._operations = operations;
        this._board = board;
        this._caddy = (CaddyBlueprint)catalog[ServiceId.Caddy].Container!;
        this._web = web;
        this._options = options.Value;
        this._file = Path.Combine(this._options.DataRoot, "panel", "remote-access.json");
        this.Settings = DataFile.Read(this._file, RemoteAccessSettings.Initial);
    }

    #endregion

    #region Public methods

    /// <summary>
    /// Reads the settings again, as after a restore put other ones in place
    /// </summary>
    public void Reload()
    {
        this.Settings = DataFile.Read(this._file, RemoteAccessSettings.Initial);
    }

    /// <summary>
    /// Turns the remote access on with some settings, or applies them again: the site served until now is taken down,
    /// then come Caddy, installed when missing because the certificate stops and restarts it, the dynamic DNS, the
    /// certificate and the site. The settings say it is on for as long as a site may be served
    /// </summary>
    /// <param name="settings">The settings</param>
    /// <param name="cancellation">Cancels the work</param>
    /// <returns>A task that completes when Caddy serves the public name</returns>
    public Task EnableAsync(RemoteAccessSettings settings, CancellationToken cancellation) => this.ChangeAsync(RemoteAccessChange.Enable, async () =>
    {
        string domain = settings.Domain!.Trim().ToLowerInvariant();
        DdnsProvider provider = DdnsProvider.Of(settings.DdnsProtocol) ?? throw new InvalidOperationException("no dynamic DNS provider");
        await this.ServeAsync(Caddyfile.Empty());
        this.Save(settings with { Enabled = false, Domain = domain });

        if (!this._board[ServiceId.Caddy].Installed)
            await this._operations.InstallAsync(ServiceId.Caddy);
        await this._host.StartDdnsAsync(provider.Configuration(domain, settings.DdnsValues), cancellation);
        await this._host.CertifyAsync(new CertificateRequest(domain, settings.Challenge, settings.DnsHook, settings.DnsValues, this._caddy.CertificateFolder), cancellation);
        this.Save(settings with { Enabled = true, Domain = domain });
        await this.ServeAsync(Caddyfile.WithSite(domain, this._options.LuxDspPort));
    });

    /// <summary>
    /// Turns the remote access off: Caddy serves nothing and ddclient stops; the settings and the certificate stay
    /// </summary>
    /// <param name="cancellation">Cancels the work</param>
    /// <returns>A task that completes when nothing of the appliance is served outside</returns>
    public Task DisableAsync(CancellationToken cancellation) => this.ChangeAsync(RemoteAccessChange.Disable, async () =>
    {
        await this.ServeAsync(Caddyfile.Empty());
        await this._host.StopDdnsAsync(cancellation);
        this.Save(this.Settings with { Enabled = false });
    });

    /// <summary>
    /// Takes down the site Caddy still has while the remote access is off; the dynamic DNS stays as it is
    /// </summary>
    /// <returns>A task that completes when Caddy serves nothing the settings do not say</returns>
    public async Task RemoveSiteLeftAsync()
    {
        string path = this._caddy.CaddyfilePath;
        if (!this.Settings.Enabled && File.Exists(path) && await File.ReadAllTextAsync(path) != Caddyfile.Empty())
            await this.ChangeAsync(RemoteAccessChange.Disable, () => this.ServeAsync(Caddyfile.Empty()));
    }

    /// <summary>
    /// Reads the state of the remote access: the public address, the addresses the public name resolves to, the expiry
    /// of the certificate and the state of ddclient
    /// </summary>
    /// <param name="cancellation">Cancels the reading</param>
    /// <returns>The state</returns>
    public async Task<RemoteAccessStatus> StatusAsync(CancellationToken cancellation)
    {
        IPAddress? publicAddress = null;
        try
        {
            using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            limit.CancelAfter(TimeSpan.FromSeconds(10));
            publicAddress = IPAddress.TryParse((await this._web.GetStringAsync(s_publicAddress, limit.Token)).Trim(), out IPAddress? parsed) ? parsed : null;
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException && !cancellation.IsCancellationRequested)
        {
            // Without the internet the public address stays unknown
        }

        IReadOnlyList<IPAddress> resolved = [];
        if (this.Settings.Domain is string domain)
        {
            try
            {
                resolved = (await Dns.GetHostAddressesAsync(domain, AddressFamily.InterNetwork, cancellation)).ToList();
            }
            catch (SocketException)
            {
                // A name that does not resolve has no address
            }
        }

        string chain = Path.Combine(this._caddy.CertificateFolder, Certificates.ChainFile);
        DateTimeOffset? expiry = File.Exists(chain) ? new DateTimeOffset(X509Certificate2.CreateFromPem(await File.ReadAllTextAsync(chain, cancellation)).NotAfter) : null;
        return new RemoteAccessStatus(publicAddress, resolved, expiry, await this._host.DdnsStateAsync());
    }

    /// <summary>
    /// The DNS providers acme.sh offers for the DNS challenge
    /// </summary>
    /// <param name="cancellation">Cancels the reading</param>
    /// <returns>The providers</returns>
    public Task<IReadOnlyList<AcmeDnsProvider>> DnsProvidersAsync(CancellationToken cancellation) => this._host.DnsProvidersAsync(cancellation);

    #endregion

    #region Private methods

    /// <summary>
    /// Runs a change of the remote access, refused while another one runs; the pages follow it while it runs, and the
    /// reason it failed, until the next change
    /// </summary>
    /// <param name="kind">The change</param>
    /// <param name="change">The work</param>
    /// <returns>A task that completes when the change is done or failed</returns>
    private async Task ChangeAsync(RemoteAccessChange kind, Func<Task> change)
    {
        if (!await this._changing.WaitAsync(0))
            throw new InvalidOperationException("remote access is already being changed");
        try
        {
            this.Running = kind;
            this.Error = null;
            this.Changed?.Invoke();
            await change();
        }
        catch (Exception error)
        {
            this.Error = error.Message;
            throw;
        }
        finally
        {
            this.Running = null;
            this._changing.Release();
            this.Changed?.Invoke();
        }
    }

    /// <summary>
    /// Writes the Caddyfile and gives Caddy, when it is installed, a container that reads it with the certificate. With
    /// Docker out of reach the Caddyfile stays the one Caddy runs with
    /// </summary>
    /// <param name="caddyfile">The text of the Caddyfile</param>
    /// <returns>A task that completes when Caddy runs with it</returns>
    private async Task ServeAsync(string caddyfile)
    {
        await this._board.RefreshAsync(CancellationToken.None);
        if (this._board.DockerProblem is string problem)
            throw new InvalidOperationException(problem);
        this._caddy.Prepare();
        DataFile.WriteText(this._caddy.CaddyfilePath, caddyfile);
        if (this._board[ServiceId.Caddy].Installed)
            await this._operations.ReconfigureAsync(ServiceId.Caddy);
    }

    /// <summary>
    /// Writes the settings, readable by root only
    /// </summary>
    /// <param name="settings">The settings</param>
    private void Save(RemoteAccessSettings settings)
    {
        DataFile.Write(this._file, settings, true);
        this.Settings = settings;
    }

    #endregion

    #region Properties

    /// <summary>
    /// The settings
    /// </summary>
    public RemoteAccessSettings Settings { get; private set; }

    /// <summary>
    /// The change that runs, none when the remote access is still
    /// </summary>
    public RemoteAccessChange? Running { get; private set; }

    /// <summary>
    /// Why the last change failed, none when it succeeded
    /// </summary>
    public string? Error { get; private set; }

    #endregion

    #region Events

    /// <summary>
    /// Raised when a change starts and when it ends
    /// </summary>
    public event Action? Changed;

    #endregion
}

/// <summary>
/// The settings of the remote access
/// </summary>
/// <param name="Enabled">Whether Caddy serves the public name</param>
/// <param name="Domain">The public name</param>
/// <param name="DdnsProtocol">The ddclient protocol of the dynamic DNS provider</param>
/// <param name="DdnsValues">The values of the fields of the provider</param>
/// <param name="Challenge">How Let's Encrypt checks the name</param>
/// <param name="DnsHook">The DNS hook of acme.sh, for the DNS challenge</param>
/// <param name="DnsValues">The variables of the API of the DNS provider, for the DNS challenge</param>
public sealed record RemoteAccessSettings(
    bool Enabled,
    string? Domain,
    string? DdnsProtocol,
    IReadOnlyDictionary<DdnsField, string> DdnsValues,
    AcmeChallenge Challenge,
    string? DnsHook,
    IReadOnlyDictionary<string, string> DnsValues)
{
    #region Properties

    /// <summary>
    /// The settings of an appliance whose remote access was never turned on
    /// </summary>
    public static RemoteAccessSettings Initial { get; } = new RemoteAccessSettings(false, null, null, new Dictionary<DdnsField, string>(), AcmeChallenge.Dns, null, new Dictionary<string, string>());

    #endregion
}

/// <summary>
/// The state of the remote access
/// </summary>
/// <param name="PublicAddress">The public IPv4 address of the home network, none when unknown</param>
/// <param name="Resolved">The IPv4 addresses the public name resolves to</param>
/// <param name="CertificateExpiry">When the certificate expires, none without a certificate</param>
/// <param name="Ddns">The state of ddclient</param>
public sealed record RemoteAccessStatus(IPAddress? PublicAddress, IReadOnlyList<IPAddress> Resolved, DateTimeOffset? CertificateExpiry, UnitState Ddns)
{
    #region Properties

    /// <summary>
    /// Whether the public name leads to the home network
    /// </summary>
    public bool Resolves => this.PublicAddress is IPAddress address && this.Resolved.Contains(address);

    #endregion
}

/// <summary>
/// A change of the remote access
/// </summary>
public enum RemoteAccessChange
{
    /// <summary>
    /// Turning it on, or applying its settings again
    /// </summary>
    Enable,

    /// <summary>
    /// Turning it off
    /// </summary>
    Disable,
}
