using Docker.DotNet;
using LuxOs.Panel.Catalog;
using LuxOs.Panel.Operations;
using LuxOs.Panel.Setup;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace LuxOs.Panel.Tests;

/// <summary>
/// LuxController is given the LuxDSP of the appliance
/// </summary>
public sealed class LuxControllerTests : IDisposable
{
    #region Fields

    /// <summary>
    /// The data root
    /// </summary>
    private readonly string _folder = Directory.CreateTempSubdirectory("lux-controller-").FullName;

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
    /// Builds the panel of the sample PC, with LuxDSP and LuxController that run
    /// </summary>
    public LuxControllerTests()
    {
        this._engine.Add("luxdsp", "running", nameof(ServiceId.LuxDsp));
        this._engine.Add("luxcontroller", "running", nameof(ServiceId.LuxController)).Image = "ghcr.io/luxhpa/luxcontroller:0.4.0";
        this._host = Machines.Sample(this._folder, this._engine, false);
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
    /// LuxController gets the address of LuxDSP on the home network, since LuxDSP takes the loopback as its proxy, stays as
    /// it is while the address does, and looks for LuxDSP on the network once the appliance has none
    /// </summary>
    /// <returns>A task that completes with the test</returns>
    [Fact]
    public async Task FollowsTheLuxDspOfTheAppliance()
    {
        ServiceOperations operations = this._host.Services.GetRequiredService<ServiceOperations>();
        await this._host.Services.GetRequiredService<ApplianceStore>().UpdateAsync(settings => settings with { Services = [ServiceId.LuxDsp, ServiceId.LuxController] });
        await this._host.Services.GetRequiredService<ServiceBoard>().RefreshAsync(CancellationToken.None);

        await operations.FollowLuxDspAsync();

        FakeContainer linked = this.Controller;
        Assert.Contains("LUXCONTROLLER_LUXDSP=192.168.1.50:8790", linked.Environment);
        Assert.Equal("ghcr.io/luxhpa/luxcontroller:0.4.0", linked.Image);

        await operations.FollowLuxDspAsync();
        Assert.Same(linked, this.Controller);

        await operations.UninstallAsync(ServiceId.LuxDsp, false);
        Assert.Equal(["LUXCONTROLLER_BIND=0.0.0.0:8791", "LUXCONTROLLER_DATA_DIR=/data"], this.Controller.Environment);
    }

    /// <summary>
    /// LuxController gets the address from the first reading of the services on, and again after a failure left its container
    /// without it
    /// </summary>
    /// <returns>A task that completes with the test</returns>
    [Fact]
    public async Task GetsTheAddressAfterAFailure()
    {
        ServiceOperations operations = this._host.Services.GetRequiredService<ServiceOperations>();
        await this._host.Services.GetRequiredService<ApplianceStore>().UpdateAsync(settings => settings with { Services = [ServiceId.LuxDsp, ServiceId.LuxController] });
        FakeContainer old = this.Controller;
        this._engine.Refuses = container => container.Id != old.Id;

        await Assert.ThrowsAsync<DockerApiException>(operations.FollowLuxDspAsync);
        Assert.Same(old, this.Controller);

        this._engine.Refuses = _ => false;
        await operations.FollowLuxDspAsync();
        Assert.Contains("LUXCONTROLLER_LUXDSP=192.168.1.50:8790", this.Controller.Environment);
    }

    /// <summary>
    /// The LuxDSP a restored configuration lists has no address until it is installed
    /// </summary>
    /// <returns>A task that completes with the test</returns>
    [Fact]
    public async Task ListedLuxDspWithoutContainerHasNoAddress()
    {
        ApplianceStore store = this._host.Services.GetRequiredService<ApplianceStore>();
        await store.UpdateAsync(settings => settings with { Services = [ServiceId.LuxDsp, ServiceId.LuxController] });
        this._engine.Containers.RemoveAll(container => container.Name == "luxdsp");
        FakeContainer controller = this.Controller;

        await this._host.Services.GetRequiredService<ServiceOperations>().FollowLuxDspAsync();

        Assert.Null(store.Current.LuxDspAddress);
        Assert.Same(controller, this.Controller);
    }

    #endregion

    #region Properties

    /// <summary>
    /// The container of LuxController
    /// </summary>
    private FakeContainer Controller => this._engine.Containers.Single(container => container.Name == "luxcontroller");

    #endregion
}
