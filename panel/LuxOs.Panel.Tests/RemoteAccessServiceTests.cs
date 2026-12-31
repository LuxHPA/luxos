using LuxHPA.Web.Hosting;
using LuxOs.Panel.Catalog;
using LuxOs.Panel.Operations;
using LuxOs.Panel.Player;
using LuxOs.Panel.RemoteAccess;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace LuxOs.Panel.Tests;

/// <summary>
/// The site Caddy serves outside and the state the panel gives of it, as the remote access changes
/// </summary>
public sealed class RemoteAccessServiceTests : IDisposable
{
    #region Fields

    /// <summary>
    /// The data root
    /// </summary>
    private readonly string _folder = Directory.CreateTempSubdirectory("remote-access-").FullName;

    /// <summary>
    /// The Docker Engine
    /// </summary>
    private readonly FakeDocker _engine = new FakeDocker();

    /// <summary>
    /// The tools of the host
    /// </summary>
    private readonly RemoteHost _remoteHost = new RemoteHost();

    #endregion

    #region Constructor

    /// <summary>
    /// Runs Caddy
    /// </summary>
    public RemoteAccessServiceTests()
    {
        this._engine.Add("caddy", "running", nameof(ServiceId.Caddy)).Image = "caddy:2.10.0";
    }

    #endregion

    #region Public methods

    /// <inheritdoc />
    public void Dispose()
    {
        this._engine.Dispose();
        Directory.Delete(this._folder, true);
    }

    /// <summary>
    /// A change of name that fails at the dynamic DNS or at the certificate leaves the old name no longer served, and the
    /// panel says so, as it does once started again; the same change then succeeds
    /// </summary>
    /// <param name="failing">The step that fails</param>
    /// <returns>A task that completes with the test</returns>
    [Theory]
    [InlineData(nameof(IRemoteHost.StartDdnsAsync))]
    [InlineData(nameof(IRemoteHost.CertifyAsync))]
    public async Task FailedChangeServesNothing(string failing)
    {
        using (IHost host = this.Panel())
        {
            RemoteAccessService remote = host.Services.GetRequiredService<RemoteAccessService>();
            await remote.EnableAsync(Settings("old.example.org"), CancellationToken.None);
            Assert.Contains("https://old.example.org", this.Served);
            Assert.True(remote.Settings.Enabled);

            this._remoteHost.Failing = failing;
            await Assert.ThrowsAsync<InvalidOperationException>(() => remote.EnableAsync(Settings("new.example.org"), CancellationToken.None));

            Assert.Equal(Caddyfile.Empty(), this.Served);
            Assert.False(remote.Settings.Enabled);
        }

        using IHost restarted = this.Panel();
        RemoteAccessService again = restarted.Services.GetRequiredService<RemoteAccessService>();
        Assert.False(again.Settings.Enabled);
        Assert.Equal("new.example.org", again.Settings.Domain);

        this._remoteHost.Failing = null;
        await again.EnableAsync(again.Settings, CancellationToken.None);
        Assert.Contains("https://new.example.org", this.Served);
        Assert.True(again.Settings.Enabled);
    }

    /// <summary>
    /// While Caddy does not start again without the site, the remote access stays on
    /// </summary>
    /// <returns>A task that completes with the test</returns>
    [Fact]
    public async Task StaysOnUntilTheSiteIsGone()
    {
        using IHost host = this.Panel();
        RemoteAccessService remote = host.Services.GetRequiredService<RemoteAccessService>();
        await remote.EnableAsync(Settings("old.example.org"), CancellationToken.None);
        FakeContainer serving = this.Caddy;
        this._engine.Refuses = container => container.Id != serving.Id;

        await Assert.ThrowsAnyAsync<Exception>(() => remote.EnableAsync(Settings("new.example.org"), CancellationToken.None));

        Assert.Same(serving, this.Caddy);
        Assert.True(remote.Settings.Enabled);
        Assert.Equal("old.example.org", remote.Settings.Domain);
    }

    /// <summary>
    /// A site still served while the remote access is off is gone once the panel starts, with the dynamic DNS as it was
    /// </summary>
    /// <returns>A task that completes with the test</returns>
    [Fact]
    public async Task StartTakesDownTheSiteLeft()
    {
        this.Leave(false, Caddyfile.WithSite("old.example.org", 5000));
        using IHost host = this.Panel();

        await StartAsync(host);

        Assert.Equal(Caddyfile.Empty(), this.Served);
        Assert.Equal("running", this.Caddy.Status);
        Assert.False(this._remoteHost.DdnsStopped);
        RemoteAccessService remote = host.Services.GetRequiredService<RemoteAccessService>();
        Assert.False(remote.Settings.Enabled);
        Assert.Null(remote.Error);
    }

    /// <summary>
    /// The start of the panel leaves Caddy and its Caddyfile alone while the remote access is on, or off with no site
    /// </summary>
    /// <param name="enabled">Whether the remote access is on</param>
    /// <param name="domain">The name of the site, none for a Caddyfile with no site</param>
    /// <returns>A task that completes with the test</returns>
    [Theory]
    [InlineData(true, "old.example.org")]
    [InlineData(true, null)]
    [InlineData(false, null)]
    public async Task StartLeavesTheRestAlone(bool enabled, string? domain)
    {
        this.Leave(enabled, domain is null ? Caddyfile.Empty() : Caddyfile.WithSite(domain, 5000));
        DateTime written = File.GetLastWriteTimeUtc(this.CaddyfilePath);
        FakeContainer running = this.Caddy;
        using IHost host = this.Panel();

        await StartAsync(host);

        Assert.Same(running, this.Caddy);
        Assert.Empty(this._engine.Stopped);
        Assert.Equal(written, File.GetLastWriteTimeUtc(this.CaddyfilePath));
        Assert.Equal(enabled, host.Services.GetRequiredService<RemoteAccessService>().Settings.Enabled);
    }

    /// <summary>
    /// The start of a panel whose remote access was never set writes no Caddyfile
    /// </summary>
    /// <returns>A task that completes with the test</returns>
    [Fact]
    public async Task StartWritesNoCaddyfile()
    {
        using IHost host = this.Panel();

        await StartAsync(host);

        Assert.False(File.Exists(this.CaddyfilePath));
    }

    /// <summary>
    /// With Docker out of reach the panel starts and gives the reason the site is still there, and its next start takes
    /// the site down
    /// </summary>
    /// <returns>A task that completes with the test</returns>
    [Fact]
    public async Task StartGoesOnWhenTheSiteStays()
    {
        this.Leave(false, Caddyfile.WithSite("old.example.org", 5000));
        FakeDocker unreachable = new FakeDocker();
        using (IHost host = this.Panel(unreachable))
        {
            RemoteAccessService remote = host.Services.GetRequiredService<RemoteAccessService>();
            unreachable.Dispose();

            await StartAsync(host);

            Assert.NotNull(remote.Error);
            Assert.False(remote.Settings.Enabled);
        }

        using IHost again = this.Panel();
        await StartAsync(again);
        Assert.Equal(Caddyfile.Empty(), this.Served);
    }

    #endregion

    #region Private methods

    /// <summary>
    /// Runs the work of the start of the panel on the containers
    /// </summary>
    /// <param name="host">The panel</param>
    /// <returns>A task that completes when the work ends</returns>
    private static async Task StartAsync(IHost host)
    {
        InterruptedUpdates start = host.Services.GetServices<IHostedService>().OfType<InterruptedUpdates>().Single();
        await start.StartAsync(CancellationToken.None);
        await start.ExecuteTask!;
    }

    /// <summary>
    /// Leaves the settings and the Caddyfile of an earlier run of the panel, with Caddy started on it
    /// </summary>
    /// <param name="enabled">Whether the settings say the remote access is on</param>
    /// <param name="caddyfile">The Caddyfile</param>
    private void Leave(bool enabled, string caddyfile)
    {
        RemoteAccessSettings settings = Settings("old.example.org") with { Enabled = enabled };
        DataFile.Write(Path.Combine(this._folder, "panel", "remote-access.json"), settings, true);
        DataFile.WriteText(this.CaddyfilePath, caddyfile);
        this.Caddy.Started = DateTime.UtcNow;
    }

    /// <summary>
    /// The settings of a public name
    /// </summary>
    /// <param name="domain">The name</param>
    /// <returns>The settings</returns>
    private static RemoteAccessSettings Settings(string domain) => RemoteAccessSettings.Initial with
    {
        Domain = domain,
        DdnsProtocol = "cloudflare",
        DdnsValues = new Dictionary<DdnsField, string> { [DdnsField.Login] = "token", [DdnsField.Password] = "test", [DdnsField.Zone] = "example.org" },
        DnsHook = "dns_cf",
    };

    /// <summary>
    /// The panel on the sample PC, as at its start
    /// </summary>
    /// <param name="engine">The Docker Engine it reaches, the one that runs Caddy when none is given</param>
    /// <returns>The host with its services</returns>
    private IHost Panel(FakeDocker? engine = null) =>
        Machines.Sample(
            this._folder, engine ?? this._engine, false, services => services.AddSingleton<IRemoteHost>(this._remoteHost));

    #endregion

    #region Properties

    /// <summary>
    /// The container of Caddy
    /// </summary>
    private FakeContainer Caddy => this._engine.Containers.Single(container => container.Name == "caddy");

    /// <summary>
    /// The Caddyfile the container of Caddy started with
    /// </summary>
    private string Served => File.GetLastWriteTimeUtc(this.CaddyfilePath) <= this.Caddy.Started
        ? File.ReadAllText(this.CaddyfilePath)
        : throw new InvalidOperationException("Caddy runs with an earlier Caddyfile");

    /// <summary>
    /// The Caddyfile on the host
    /// </summary>
    private string CaddyfilePath => Path.Combine(this._folder, "caddy", "config", "Caddyfile");

    #endregion

    #region Nested types

    /// <summary>
    /// The tools of the host, with one step that fails
    /// </summary>
    private sealed class RemoteHost : IRemoteHost
    {
        /// <summary>
        /// The step that fails, none when all succeed
        /// </summary>
        public string? Failing { get; set; }

        /// <summary>
        /// Whether ddclient was stopped
        /// </summary>
        public bool DdnsStopped { get; private set; }

        /// <inheritdoc />
        public Task StartDdnsAsync(string configuration, CancellationToken cancellation) => this.StepAsync(nameof(this.StartDdnsAsync));

        /// <inheritdoc />
        public Task StopDdnsAsync(CancellationToken cancellation)
        {
            this.DdnsStopped = true;
            return Task.CompletedTask;
        }

        /// <inheritdoc />
        public Task<UnitState> DdnsStateAsync() => Task.FromResult(UnitState.Active);

        /// <inheritdoc />
        public Task<IReadOnlyList<AcmeDnsProvider>> DnsProvidersAsync(CancellationToken cancellation) => Task.FromResult<IReadOnlyList<AcmeDnsProvider>>([]);

        /// <inheritdoc />
        public Task CertifyAsync(CertificateRequest request, CancellationToken cancellation) => this.StepAsync(nameof(this.CertifyAsync));

        /// <summary>
        /// Runs a step
        /// </summary>
        /// <param name="step">The step</param>
        /// <returns>A task that fails for the step that does</returns>
        private Task StepAsync(string step) => step == this.Failing ? Task.FromException(new InvalidOperationException(step)) : Task.CompletedTask;
    }

    #endregion
}
