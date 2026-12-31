using Docker.DotNet;
using LuxOs.Panel.Catalog;
using LuxOs.Panel.Configuration;
using LuxOs.Panel.Setup;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace LuxOs.Panel.Tests;

/// <summary>
/// The time zone of the appliance reaches the media servers
/// </summary>
public sealed class ApplianceTimeZoneTests : IDisposable
{
    #region Constants

    /// <summary>
    /// The time zone the appliance has before the change
    /// </summary>
    private const string Before = "Asia/Tokyo";

    #endregion

    #region Static fields

    /// <summary>
    /// The time zone the change gives: the one of this computer, so that the clock of the other tests stays as it is
    /// </summary>
    private static readonly string s_after = TimeZoneInfo.Local.Id;

    #endregion

    #region Fields

    /// <summary>
    /// The data root
    /// </summary>
    private readonly string _folder = Directory.CreateTempSubdirectory("time-zone-").FullName;

    /// <summary>
    /// The Docker Engine
    /// </summary>
    private readonly FakeDocker _engine = new FakeDocker();

    /// <summary>
    /// The services of the panel
    /// </summary>
    private readonly IHost _host;

    #endregion

    #region Constructor

    /// <summary>
    /// Builds the panel of the sample PC, with LuxDSP that runs
    /// </summary>
    public ApplianceTimeZoneTests()
    {
        this._engine.Add("luxdsp", "running", nameof(ServiceId.LuxDsp));
        this._host = Machines.Sample(this._folder, this._engine, false, services => services.PostConfigure<PanelOptions>(options => options.TimeZone = Before));
    }

    #endregion

    #region Public methods

    /// <inheritdoc />
    public void Dispose()
    {
        this._host.Dispose();
        this._engine.Dispose();
        Directory.Delete(this._folder, true);
    }

    /// <summary>
    /// The media server installed gets the new time zone at the version it runs, and the other services stay as they are
    /// </summary>
    /// <param name="service">The media server</param>
    /// <param name="name">The name of its container</param>
    /// <returns>A task that completes with the test</returns>
    [Theory]
    [InlineData(ServiceId.Lms, "lms")]
    [InlineData(ServiceId.Roon, "roonserver")]
    [InlineData(ServiceId.Navidrome, "navidrome")]
    public async Task ReachesTheMediaServer(ServiceId service, string name)
    {
        FakeContainer luxDsp = this.Container("luxdsp");
        FakeContainer server = this.AddServer(service, name);

        await this.TimeZone.SetAsync(s_after, CancellationToken.None);

        FakeContainer changed = this.Container(name);
        Assert.Contains($"TZ={s_after}", changed.Environment);
        Assert.EndsWith(":1.2.3", changed.Image);
        Assert.NotSame(server, changed);
        Assert.Same(luxDsp, this.Container("luxdsp"));

        await this.TimeZone.SetAsync(s_after, CancellationToken.None);
        Assert.Same(changed, this.Container(name));
    }

    /// <summary>
    /// A media server that does not start again leaves the appliance in the time zone it had, and the change can be made
    /// again
    /// </summary>
    /// <returns>A task that completes with the test</returns>
    [Fact]
    public async Task FailedChangeCanBeMadeAgain()
    {
        FakeContainer server = this.AddServer(ServiceId.Lms, "lms");
        this._engine.Refuses = container => container.Id != server.Id;

        await Assert.ThrowsAsync<DockerApiException>(() => this.TimeZone.SetAsync(s_after, CancellationToken.None));
        Assert.Equal(Before, this.TimeZone.Current);
        Assert.Same(server, this.Container("lms"));

        this._engine.Refuses = _ => false;
        await this.TimeZone.SetAsync(s_after, CancellationToken.None);
        Assert.Contains($"TZ={s_after}", this.Container("lms").Environment);
        Assert.Equal(s_after, this._host.Services.GetRequiredService<ApplianceStore>().Current.TimeZone);
    }

    #endregion

    #region Private methods

    /// <summary>
    /// Runs a media server in the time zone the appliance has
    /// </summary>
    /// <param name="service">The media server</param>
    /// <param name="name">The name of its container</param>
    /// <returns>Its container</returns>
    private FakeContainer AddServer(ServiceId service, string name)
    {
        FakeContainer server = this._engine.Add(name, "running", service.ToString());
        server.Image = "server:1.2.3";
        server.Environment = [$"TZ={Before}"];
        return server;
    }

    /// <summary>
    /// A container by its name
    /// </summary>
    /// <param name="name">The name</param>
    /// <returns>The container</returns>
    private FakeContainer Container(string name) => this._engine.Containers.Single(container => container.Name == name);

    #endregion

    #region Properties

    /// <summary>
    /// The time zone of the appliance
    /// </summary>
    private ApplianceTimeZone TimeZone => this._host.Services.GetRequiredService<ApplianceTimeZone>();

    #endregion
}
