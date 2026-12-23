using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using LuxHPA.Api;
using LuxHPA.Api.Json;
using LuxOs.Panel.Catalog;
using LuxOs.Panel.Configuration;
using LuxOs.Panel.Network;
using Microsoft.Extensions.Options;

namespace LuxOs.Panel.Containers;

/// <summary>
/// The API of the LuxDSP of the appliance, reached on an address of the home network of the host: LuxDSP opens a
/// session without a password to a client of the home network, and the address of the host itself counts as one
/// </summary>
public sealed class LuxDspClient
{
    #region Constants

    /// <summary>
    /// The port of the SlimProto stream of a media server
    /// </summary>
    private const ushort SlimProtoPort = 3483;

    /// <summary>
    /// The port of the web interface of LMS, which its control uses
    /// </summary>
    private const ushort LmsWebPort = 9000;

    /// <summary>
    /// The address of a media server on the same host
    /// </summary>
    private const string LocalHost = "127.0.0.1";

    #endregion

    #region Static fields

    /// <summary>
    /// How long LuxDSP has to answer after its container started
    /// </summary>
    private static readonly TimeSpan s_startup = TimeSpan.FromSeconds(90);

    #endregion

    #region Fields

    /// <summary>
    /// The network of the host
    /// </summary>
    private readonly INetworkSettings _network;

    /// <summary>
    /// The settings of the panel
    /// </summary>
    private readonly PanelOptions _options;

    #endregion

    #region Constructor

    /// <summary>
    /// Creates the client
    /// </summary>
    /// <param name="network">The network of the host, whose address reaches LuxDSP</param>
    /// <param name="options">The settings of the panel</param>
    public LuxDspClient(INetworkSettings network, IOptions<PanelOptions> options)
    {
        this._network = network;
        this._options = options.Value;
    }

    #endregion

    #region Public methods

    /// <summary>
    /// What the Vulkan check of LuxDSP found at its start, once LuxDSP answers
    /// </summary>
    /// <param name="cancellation">Cancels the requests</param>
    /// <returns>The outcome of the check</returns>
    public async Task<VulkanReport> VulkanAsync(CancellationToken cancellation)
    {
        using HttpClient client = await OpenAsync(await this.AddressAsync(cancellation), cancellation);
        SystemInfo system = (await client.GetFromJsonAsync("api/system", ApiJsonContext.Relaxed.SystemInfo, cancellation))!;
        return system.Vulkan;
    }

    /// <summary>
    /// Sets the media server of the same host as the source of LuxDSP, with its control for LMS; the other settings stay
    /// </summary>
    /// <param name="mediaServer">The media server, LMS or Roon</param>
    /// <param name="cancellation">Cancels the requests</param>
    /// <returns>A task that completes when LuxDSP saved the source</returns>
    public async Task UseLocalSourceAsync(ServiceId mediaServer, CancellationToken cancellation)
    {
        using HttpClient client = await OpenAsync(await this.AddressAsync(cancellation), cancellation);
        RuntimeSettings current = (await client.GetFromJsonAsync("api/settings", ApiJsonContext.Relaxed.RuntimeSettings, cancellation))!;
        TransportSettings stream = new TransportSettings.SlimProto(SlimProtoPort);
        SourceUpdate source = mediaServer == ServiceId.Lms
            ? new SourceUpdate.Lms(LocalHost, stream, new LmsControlUpdate(LmsWebPort))
            : new SourceUpdate.Roon(LocalHost, stream, null);
        SettingsUpdate update = new SettingsUpdate(current.Revision, source, current.MaxPipelines, current.Engine);
        using HttpResponseMessage response = await client.PutAsJsonAsync("api/settings", update, ApiJsonContext.Relaxed.SettingsUpdate, cancellation);
        response.EnsureSuccessStatusCode();
    }

    #endregion

    #region Private methods

    /// <summary>
    /// The address of LuxDSP on the home network: the first IPv4 address of a connected interface of the host
    /// </summary>
    /// <param name="cancellation">Cancels the reading of the network</param>
    /// <returns>The address</returns>
    private async Task<Uri> AddressAsync(CancellationToken cancellation)
    {
        IReadOnlyList<HostInterface> interfaces = await this._network.InterfacesAsync(cancellation);
        IPAddress address = interfaces.Where(entry => entry.Connected).SelectMany(entry => entry.Addresses).First(entry => entry.Address.AddressFamily == AddressFamily.InterNetwork).Address;
        return new Uri($"http://{address}:{this._options.LuxDspPort}/");
    }

    /// <summary>
    /// Waits for LuxDSP to answer and opens a session of the home network, whose cookie and token the client carries
    /// </summary>
    /// <param name="address">The address of LuxDSP</param>
    /// <param name="cancellation">Cancels the requests</param>
    /// <returns>The client of the session</returns>
    private static async Task<HttpClient> OpenAsync(Uri address, CancellationToken cancellation)
    {
        HttpClient client = new HttpClient(new SocketsHttpHandler { CookieContainer = new CookieContainer() }) { BaseAddress = address, Timeout = TimeSpan.FromSeconds(30) };
        using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        limit.CancelAfter(s_startup);
        while (true)
        {
            try
            {
                using HttpResponseMessage health = await client.GetAsync("api/health", limit.Token);
                if (health.IsSuccessStatusCode)
                    break;
            }
            catch (HttpRequestException)
            {
                // LuxDSP is still starting
            }
            await Task.Delay(1000, limit.Token);
        }

        using HttpResponseMessage login = await client.PostAsJsonAsync("api/auth/login", new LoginRequest(string.Empty, null, "Lux OS"), ApiJsonContext.Relaxed.LoginRequest, cancellation);
        login.EnsureSuccessStatusCode();
        AuthSession session = (await login.Content.ReadFromJsonAsync(ApiJsonContext.Relaxed.AuthSession, cancellation))!;
        client.DefaultRequestHeaders.Add("X-CSRF-Token", session.CsrfToken);
        return client;
    }

    #endregion
}
