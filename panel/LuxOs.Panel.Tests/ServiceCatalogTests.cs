using Docker.DotNet.Models;
using LuxHPA.Api;
using LuxOs.Panel.Catalog;
using LuxOs.Panel.Configuration;
using LuxOs.Panel.Graphics;
using LuxOs.Panel.HostSystem;
using LuxOs.Panel.Operations;
using LuxOs.Panel.Setup;
using Microsoft.Extensions.Options;

namespace LuxOs.Panel.Tests;

/// <summary>
/// The rules of the catalog and the container Roon Server gets
/// </summary>
public sealed class ServiceCatalogTests
{
    #region Fields

    /// <summary>
    /// The catalog of a PC
    /// </summary>
    private readonly ServiceCatalog _catalog = Machines.Catalog(new PanelOptions
    {
        DataRoot = "/var/lib/lux",
        MusicPath = "/srv/music",
        TimeZone = "Europe/Rome",
    }, Machines.Pc);

    #endregion

    #region Public methods

    /// <summary>
    /// The screen of the console gets the installed services it shows, by the names it reads, and nothing else
    /// </summary>
    [Fact]
    public void ConsoleServices()
    {
        Assert.Equal("""{"services":["luxdsp","luxcontroller","lms"]}""",
            ConsoleServiceList.Content(this._catalog.Entries.Where(entry => entry.Id != ServiceId.Roon)));
        Assert.Equal("""{"services":[]}""", ConsoleServiceList.Content([this._catalog[ServiceId.Panel]]));
    }

    [Theory]
    [InlineData(ServiceId.Caddy)]
    [InlineData(ServiceId.Panel)]
    public void CaddyAndPanelCannotBeUninstalled(ServiceId id)
    {
        Assert.False(this._catalog[id].Removable);
    }

    [Theory]
    [InlineData(ServiceId.LuxDsp)]
    [InlineData(ServiceId.LuxPlayer)]
    [InlineData(ServiceId.LuxController)]
    [InlineData(ServiceId.Lms)]
    [InlineData(ServiceId.Roon)]
    public void OtherServicesCanBeUninstalled(ServiceId id)
    {
        Assert.True(this._catalog[id].Removable);
    }

    [Theory]
    [InlineData(ServiceId.Roon, ServiceId.Lms)]
    [InlineData(ServiceId.Lms, ServiceId.Roon)]
    public void OneMediaServerBlocksTheOther(ServiceId wanted, ServiceId installed)
    {
        Assert.Equal(installed, this._catalog.Blocker(wanted, [ServiceId.LuxDsp, installed])?.Id);
    }

    /// <summary>
    /// LuxDSP plays each media server as the source of its own kind, on the same host, and LMS with its control
    /// </summary>
    [Fact]
    public void EachMediaServerIsItsOwnSource()
    {
        TransportSettings stream = new TransportSettings.SlimProto(3483);

        Assert.Equal(
            new Dictionary<ServiceId, SourceUpdate>
            {
                [ServiceId.Lms] = new SourceUpdate.Lms("127.0.0.1", stream, new LmsControlUpdate(9000)),
                [ServiceId.Roon] = new SourceUpdate.Roon("127.0.0.1", stream, null),
            },
            this._catalog.Entries.Where(entry => entry.MediaServer).ToDictionary(entry => entry.Id, entry => entry.Source!));
    }

    [Fact]
    public void MediaServerDoesNotBlockLux()
    {
        Assert.Null(this._catalog.Blocker(ServiceId.LuxDsp, [ServiceId.Lms]));
        Assert.Null(this._catalog.Blocker(ServiceId.Lms, [ServiceId.LuxDsp, ServiceId.LuxPlayer, ServiceId.Caddy]));
    }

    [Fact]
    public void RoonRunsTheImageOfRoonLabsOnTheHostNetwork()
    {
        ContainerBlueprint roon = this._catalog[ServiceId.Roon].Container!;
        Docker.DotNet.Models.CreateContainerParameters parameters = roon.Parameters(ServiceId.Roon, "1.0.8");

        Assert.Equal("ghcr.io/roonlabs/roonserver:1.0.8", parameters.Image);
        Assert.Equal("host", parameters.HostConfig!.NetworkMode);
        Assert.Equal(["/var/lib/lux/roon:/Roon", "/srv/music:/Music:ro,rslave"], parameters.HostConfig!.Binds);
        Assert.Contains("TZ=Europe/Rome", parameters.Env!);
        Assert.Equal(UpdatePolicy.Image, this._catalog[ServiceId.Roon].Update);
    }

    /// <summary>
    /// A Raspberry Pi has the services of a PC but Roon Server, which a configuration or an alert of a PC still names
    /// </summary>
    [Fact]
    public void RaspberryPiHasNoRoon()
    {
        ServiceCatalog raspberryPi = Machines.Catalog(new PanelOptions(), Machines.RaspberryPi);

        Assert.Equal(this._catalog.Shown.Except([ServiceId.Roon]), raspberryPi.Shown);
        Assert.Equal("Roon Server", raspberryPi[ServiceId.Roon].Name);
        Assert.Equal([raspberryPi[ServiceId.Roon].Container!.DataFolder], raspberryPi.UnusableData);
        Assert.Empty(this._catalog.UnusableData);
    }

    [Fact]
    public void LuxDspWithoutGraphicsGetsNoDevice()
    {
        HostConfig host = LuxDspHost(null, Machines.Pc);

        Assert.Null(host.DeviceRequests);
        Assert.Null(host.Devices);
    }

    [Fact]
    public void LuxDspGetsAnNvidiaCardThroughCdi()
    {
        HostConfig host = LuxDspHost(new GraphicsAssignment("NVIDIA GeForce RTX 3060", "nvidia.com/gpu=0", null, null), Machines.Pc);

        DeviceRequest request = Assert.Single(host.DeviceRequests!);
        Assert.Equal("cdi", request.Driver);
        Assert.Equal(["nvidia.com/gpu=0"], request.DeviceIDs);
        Assert.Null(host.Devices);
    }

    [Fact]
    public void LuxDspGetsTheRenderNodeAndItsGroupForIntelAndAmd()
    {
        HostConfig host = LuxDspHost(new GraphicsAssignment("AMD Radeon RX 6600", null, "/dev/dri/renderD129", 993), Machines.Pc);

        DeviceMapping device = Assert.Single(host.Devices!);
        Assert.Equal("/dev/dri/renderD129", device.PathOnHost);
        Assert.Equal("/dev/dri/renderD129", device.PathInContainer);
        Assert.Equal(["993"], host.GroupAdd);
        Assert.Null(host.DeviceRequests);
    }

    [Fact]
    public void LuxDspAlwaysGetsTheGraphicsOfARaspberryPi()
    {
        HostConfig host = LuxDspHost(null, Machines.RaspberryPi);

        Assert.Contains("/dev/dri:/dev/dri", host.Binds!);
        Assert.Equal(["c 226:* rwm"], host.DeviceCgroupRules);
        // A device named here would keep the container from starting on a board without a GPU
        Assert.Null(host.Devices);
    }

    #endregion

    #region Private methods

    /// <summary>
    /// The settings of the container of LuxDSP on the host on an appliance that gives it a graphics card
    /// </summary>
    /// <param name="graphics">The card, or <see langword="null"/> for none</param>
    /// <param name="platform">The machine of the appliance</param>
    /// <returns>The settings</returns>
    private static HostConfig LuxDspHost(GraphicsAssignment? graphics, HostPlatform platform)
    {
        string root = Directory.CreateTempSubdirectory().FullName;
        try
        {
            PanelOptions options = new PanelOptions { DataRoot = root };
            ApplianceStore store = new ApplianceStore(Options.Create(options));
            store.UpdateAsync(settings => settings with { Graphics = graphics }).GetAwaiter().GetResult();
            ContainerBlueprint luxDsp = new ServiceCatalog(Options.Create(options), store, platform)[ServiceId.LuxDsp].Container!;
            return luxDsp.Parameters(ServiceId.LuxDsp, "0.4.0").HostConfig!;
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    #endregion
}
