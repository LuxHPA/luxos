using System.Net;
using System.Net.Sockets;
using LuxHPA.Api;
using LuxHPA.Api.Client;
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

    /// <summary>
    /// The log of the panel
    /// </summary>
    private readonly ILogger<LuxDspClient> _logger;

    #endregion

    #region Constructor

    /// <summary>
    /// Creates the client
    /// </summary>
    /// <param name="network">The network of the host, whose address reaches LuxDSP</param>
    /// <param name="options">The settings of the panel</param>
    /// <param name="logger">The log of the panel</param>
    public LuxDspClient(INetworkSettings network, IOptions<PanelOptions> options, ILogger<LuxDspClient> logger)
    {
        this._network = network;
        this._options = options.Value;
        this._logger = logger;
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
        using LocalSession session = await this.OpenAsync(cancellation);
        return (await new SettingsClient(session).GetSystemAsync(cancellation)).Vulkan;
    }

    /// <summary>
    /// The address of LuxDSP on the home network: the first IPv4 address of a connected interface of the host. LuxDSP
    /// takes the loopback as the proxy of the remote access, whose clients need a password
    /// </summary>
    /// <param name="cancellation">Cancels the reading of the network</param>
    /// <returns>The address, or <see langword="null"/> while no interface is connected</returns>
    public async Task<Uri?> AddressAsync(CancellationToken cancellation)
    {
        IReadOnlyList<HostInterface> interfaces = await this._network.InterfacesAsync(cancellation);
        InterfaceAddress? own = interfaces.Where(entry => entry.Connected).SelectMany(entry => entry.Addresses).FirstOrDefault(entry => entry.Address.AddressFamily == AddressFamily.InterNetwork);
        return own is null ? null : new Uri($"http://{own.Address}:{this._options.LuxDspPort}/");
    }

    /// <summary>
    /// Points LuxDSP at the media server of the appliance: one without accounts becomes its source and the other
    /// settings stay, one with accounts is proposed to the person, who enters it with theirs
    /// </summary>
    /// <param name="server">The media server</param>
    /// <param name="cancellation">Cancels the requests</param>
    /// <returns>A task that completes when LuxDSP saved the source or the proposal</returns>
    public async Task UseSourceAsync(CatalogEntry server, CancellationToken cancellation)
    {
        using LocalSession session = await this.OpenAsync(cancellation);
        SettingsClient settings = new SettingsClient(session);
        if (server.ProposedSource is ProposedSource proposed)
        {
            await settings.ProposeSourceAsync(proposed, cancellation);
            return;
        }
        RuntimeSettings current = await settings.GetSettingsAsync(cancellation);
        SettingsUpdate update = new SettingsUpdate(current.Revision, server.Source!, current.MaxPipelines, current.Engine);
        await settings.UpdateSettingsAsync(update, cancellation);
    }

    #endregion

    #region Private methods

    /// <summary>
    /// Opens a session, once LuxDSP answers
    /// </summary>
    /// <param name="cancellation">Cancels the requests</param>
    /// <returns>The session</returns>
    private async Task<LocalSession> OpenAsync(CancellationToken cancellation)
    {
        Uri address = await this.AddressAsync(cancellation)
            ?? throw new InvalidOperationException("no network is connected");
        LocalSession session = new LocalSession(address, this._logger);
        try
        {
            using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            limit.CancelAfter(s_startup);
            SessionOutcome outcome;
            while ((outcome = await session.OpenSessionAsync(limit.Token)) == SessionOutcome.Unreachable)
                await Task.Delay(1000, limit.Token);
            return outcome == SessionOutcome.Open ? session : throw new InvalidOperationException("LuxDSP asks for a password");
        }
        catch
        {
            session.Dispose();
            throw;
        }
    }

    #endregion

    #region Nested classes

    /// <summary>
    /// A session of the home network, for one operation
    /// </summary>
    /// <param name="address">The address of LuxDSP</param>
    /// <param name="logger">The log of the panel</param>
    private sealed class LocalSession(Uri address, ILogger logger)
        : SessionClient(
            new HttpClient(new SocketsHttpHandler { CookieContainer = new CookieContainer() }) { BaseAddress = address, Timeout = TimeSpan.FromSeconds(30) },
            ApiJsonContext.Relaxed.Options,
            logger), IDisposable
    {
        /// <inheritdoc />
        public void Dispose() => this.Http.Dispose();
    }

    #endregion
}
