using System.Net;
using System.Text.Json.Nodes;
using LuxOs.Panel.Catalog;
using LuxOs.Panel.Configuration;
using LuxOs.Panel.Containers;
using LuxOs.Panel.Network;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace LuxOs.Panel.Tests;

/// <summary>
/// The panel on the API of LuxDSP, against a LuxDSP that starts late
/// </summary>
public sealed class LuxDspClientTests : IDisposable
{
    #region Fields

    /// <summary>
    /// The media servers of the appliance
    /// </summary>
    private readonly ServiceCatalog _catalog = Machines.Catalog(new PanelOptions(), Machines.Pc);

    /// <summary>
    /// LuxDSP
    /// </summary>
    private readonly WebApplication _luxDsp;

    /// <summary>
    /// The requests LuxDSP answered, in order
    /// </summary>
    private readonly List<string> _requests = [];

    /// <summary>
    /// How many requests LuxDSP refuses while it starts
    /// </summary>
    private int _starting = 1;

    /// <summary>
    /// Whether LuxDSP asks for a password
    /// </summary>
    private bool _loginRequired;

    /// <summary>
    /// The settings or the proposal LuxDSP received
    /// </summary>
    private JsonNode? _saved;

    #endregion

    #region Constructor

    /// <summary>
    /// Starts LuxDSP on a free port of this computer
    /// </summary>
    public LuxDspClientTests()
    {
        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        this._luxDsp = builder.Build();
        this._luxDsp.Run(async context => await (await this.AnswerAsync(context.Request)).ExecuteAsync(context));
        this._luxDsp.Start();
    }

    #endregion

    #region Public methods

    /// <inheritdoc />
    public void Dispose() => ((IDisposable)this._luxDsp).Dispose();

    /// <summary>
    /// Once LuxDSP answers, the source is saved on a session without a password, over the revision read and with the other
    /// settings as they were
    /// </summary>
    /// <returns>A task that completes with the test</returns>
    [Fact]
    public async Task SourceChangesAlone()
    {
        await this.Client().UseSourceAsync(this._catalog[ServiceId.Roon], CancellationToken.None);

        Assert.Equal(["GET /api/setup", "POST /api/auth/login", "GET /api/settings", "PUT /api/settings"], this._requests);
        Assert.Equal("roon", (string?)this._saved!["source"]!["kind"]);
        Assert.Equal(7, (int?)this._saved["revision"]);
        Assert.Equal(3, (int?)this._saved["max_pipelines"]);
        Assert.True((bool?)this._saved["engine"]!["multi_threaded"]);
    }

    /// <summary>
    /// A media server with accounts is proposed with its address, and the settings of LuxDSP stay as they are
    /// </summary>
    /// <returns>A task that completes with the test</returns>
    [Fact]
    public async Task AMediaServerWithAccountsIsProposed()
    {
        await this.Client().UseSourceAsync(this._catalog[ServiceId.Jellyfin], CancellationToken.None);

        Assert.Equal(["GET /api/setup", "POST /api/auth/login", "POST /api/settings/jellyfin-proposal"], this._requests);
        Assert.Equal("http://127.0.0.1:8096", (string?)this._saved!["address"]);
    }

    /// <summary>
    /// A LuxDSP that asks for a password receives none
    /// </summary>
    /// <returns>A task that completes with the test</returns>
    [Fact]
    public async Task PasswordIsNotTried()
    {
        this._loginRequired = true;

        await Assert.ThrowsAsync<InvalidOperationException>(() => this.Client().VulkanAsync(CancellationToken.None));

        Assert.Equal(["GET /api/setup"], this._requests);
    }

    #endregion

    #region Private methods

    /// <summary>
    /// The client of the panel, on the port of LuxDSP
    /// </summary>
    /// <returns>The client</returns>
    private LuxDspClient Client() => new LuxDspClient(
        new Loopback(),
        Options.Create(new PanelOptions { LuxDspPort = new Uri(this._luxDsp.Urls.Single()).Port }),
        NullLogger<LuxDspClient>.Instance);

    /// <summary>
    /// Answers a request
    /// </summary>
    /// <param name="request">The request</param>
    /// <returns>The answer</returns>
    private async Task<IResult> AnswerAsync(HttpRequest request)
    {
        if (this._starting-- > 0)
            return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);

        string asked = $"{request.Method} {request.Path}";
        this._requests.Add(asked);
        switch (asked)
        {
            case "GET /api/setup":
                return Results.Json(new JsonObject { ["login_required"] = this._loginRequired, ["wizard_required"] = false });
            case "POST /api/auth/login":
                return Results.Json(new JsonObject { ["authenticated"] = true, ["csrf_token"] = "open" });
            case "PUT /api/settings" or "POST /api/settings/jellyfin-proposal" when request.Headers["X-CSRF-Token"] != "open":
                return Results.StatusCode(StatusCodes.Status403Forbidden);
            case "PUT /api/settings" or "POST /api/settings/jellyfin-proposal":
                this._saved = await JsonNode.ParseAsync(request.Body);
                break;
        }
        return Results.Text("""{"revision":7,"source":null,"max_pipelines":3,"engine":{"multi_threaded":true,"backend":{"kind":"cpu"}}}""", "application/json");
    }

    #endregion

    #region Nested types

    /// <summary>
    /// A network with one interface, at the address of this computer
    /// </summary>
    private sealed class Loopback : INetworkSettings
    {
        /// <inheritdoc />
        public Task<IReadOnlyList<HostInterface>> InterfacesAsync(CancellationToken cancellation) => Task.FromResult<IReadOnlyList<HostInterface>>(
            [new HostInterface("lo", NetworkKind.Ethernet, true, Addressing.Automatic, [new InterfaceAddress(IPAddress.Loopback, 8)], null, [], null, null)]);

        /// <inheritdoc />
        public Task<IReadOnlyList<WifiNetwork>> ScanAsync(string interfaceName, CancellationToken cancellation) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task<IPAddress> ApplyAsync(NetworkChange change, CancellationToken cancellation) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task ForgetWifiAsync(string interfaceName) => throw new NotSupportedException();
    }

    #endregion
}
