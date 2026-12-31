using Docker.DotNet.Models;
using LuxHPA.Api;
using LuxOs.Panel.Catalog;
using LuxOs.Panel.Configuration;
using LuxOs.Panel.Graphics;
using LuxOs.Panel.HostSystem;
using LuxOs.Panel.Operations;
using LuxOs.Panel.Releases;
using LuxOs.Panel.Setup;
using Microsoft.Extensions.Options;
using ServiceStatus = LuxOs.Panel.Operations.ServiceStatus;

namespace LuxOs.Panel.Tests;

/// <summary>
/// The rules of the catalog and the containers the media servers get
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
        Assert.Equal("""{"services":["luxdsp","luxcontroller","lms","roon","navidrome","jellyfin","plex"]}""",
            ConsoleServiceList.Content(this._catalog.Entries));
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
    [InlineData(ServiceId.Navidrome)]
    [InlineData(ServiceId.Jellyfin)]
    [InlineData(ServiceId.Plex)]
    public void OtherServicesCanBeUninstalled(ServiceId id)
    {
        Assert.True(this._catalog[id].Removable);
    }

    [Theory]
    [InlineData(ServiceId.Roon, ServiceId.Lms)]
    [InlineData(ServiceId.Lms, ServiceId.Roon)]
    [InlineData(ServiceId.Navidrome, ServiceId.Plex)]
    [InlineData(ServiceId.Jellyfin, ServiceId.Lms)]
    [InlineData(ServiceId.Plex, ServiceId.Jellyfin)]
    public void OneMediaServerBlocksTheOther(ServiceId wanted, ServiceId installed)
    {
        Assert.Equal(installed, this._catalog.Blocker(wanted, [ServiceId.LuxDsp, installed])?.Id);
    }

    /// <summary>
    /// LuxDSP plays each media server as the source of its own kind, on the same host, and LMS with its control; one
    /// with accounts is proposed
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
            this._catalog.Entries.Where(entry => entry.Source is not null)
                .ToDictionary(entry => entry.Id, entry => entry.Source!));
        Assert.Equal(
            new Dictionary<ServiceId, ProposedSource>
            {
                [ServiceId.Navidrome] = new ProposedSource("opensubsonic", "http://127.0.0.1:4533"),
                [ServiceId.Jellyfin] = new ProposedSource("jellyfin", "http://127.0.0.1:8096"),
                [ServiceId.Plex] = new ProposedSource("plex", "http://127.0.0.1:32400"),
            },
            this._catalog.Entries.Where(entry => entry.ProposedSource is not null)
                .ToDictionary(entry => entry.Id, entry => entry.ProposedSource!));
    }

    [Fact]
    public void MediaServerDoesNotBlockLux()
    {
        Assert.Null(this._catalog.Blocker(ServiceId.LuxDsp, [ServiceId.Lms]));
        Assert.Null(this._catalog.Blocker(ServiceId.Lms, [ServiceId.LuxDsp, ServiceId.LuxPlayer, ServiceId.Caddy]));
    }

    /// <summary>
    /// Each media server runs its official image on the host network, in the time zone of the appliance, with its data
    /// in its own folder and the music read only
    /// </summary>
    /// <param name="id">The media server</param>
    /// <param name="image">Its image</param>
    /// <param name="binds">Its mounts</param>
    [Theory]
    [InlineData(ServiceId.Lms, "lmscommunity/lyrionmusicserver:1",
        new[]
        {
            "/var/lib/lux/lms/config:/config",
            "/var/lib/lux/lms/playlist:/playlist",
            "/srv/music:/music:ro,rslave",
        })]
    [InlineData(ServiceId.Roon, "ghcr.io/roonlabs/roonserver:1",
        new[] { "/var/lib/lux/roon:/Roon", "/srv/music:/Music:ro,rslave" })]
    [InlineData(ServiceId.Navidrome, "deluan/navidrome:1",
        new[]
        {
            "/var/lib/lux/navidrome:/data",
            "/srv/music:/music:ro,rslave",
            "/usr/share/zoneinfo:/usr/share/zoneinfo:ro",
        })]
    [InlineData(ServiceId.Jellyfin, "jellyfin/jellyfin:1",
        new[]
        {
            "/var/lib/lux/jellyfin/config:/config",
            "/var/lib/lux/jellyfin/cache:/cache",
            "/srv/music:/music:ro,rslave",
        })]
    [InlineData(ServiceId.Plex, "plexinc/pms-docker:1",
        new[]
        {
            "/var/lib/lux/plex/config:/config",
            "/var/lib/lux/plex/transcode:/transcode",
            "/srv/music:/music:ro,rslave",
        })]
    public void AMediaServerRunsItsOfficialImageOnTheHostNetwork(ServiceId id, string image, string[] binds)
    {
        CreateContainerParameters parameters = this._catalog[id].Container!.Parameters(id, "1");

        Assert.Equal(image, parameters.Image);
        Assert.Equal("host", parameters.HostConfig!.NetworkMode);
        Assert.Equal(binds, parameters.HostConfig!.Binds);
        Assert.Contains("TZ=Europe/Rome", parameters.Env!);
        Assert.Equal(UpdatePolicy.Image, this._catalog[id].Update);
    }

    /// <summary>
    /// The version available of an image is its highest release tag, in the way the image writes them, and an older
    /// one installed moves to it
    /// </summary>
    /// <param name="id">The service</param>
    /// <param name="installed">The tag installed</param>
    /// <param name="latest">The highest release tag</param>
    /// <param name="others">Other tags of the image</param>
    [Theory]
    [InlineData(ServiceId.Navidrome, "0.65.0", "0.66.0", new[] { "latest", "develop", "pr-6474", "0.9.0", "0.66" })]
    [InlineData(ServiceId.Jellyfin, "12.3", "12.4",
        new[] { "latest", "12", "10.11.11", "12.5-rc1", "12.4.20261026-211555", "2026122112", "20201231.8-unstable" })]
    [InlineData(ServiceId.Plex, "1.43.5.11029-6bf8af3f0", "1.43.5.11079-b3b13e506",
        new[] { "latest", "beta", "plexpass", "1.43.5.11079-b3b13e506-arm64", "1.9.7.4460-a39b25852" })]
    public void AnImageUpdatesToItsHighestReleaseTag(ServiceId id, string installed, string latest, string[] others)
    {
        CatalogEntry entry = this._catalog[id];
        SemanticVersion? highest = SemanticVersion.Highest([installed, latest, .. others], entry.ReleaseTags);
        UpdateResult result = new UpdateResult(
            DateTimeOffset.UnixEpoch,
            new Available<SystemRelease?>(null, null),
            new Available<LuxRelease?>(null, null),
            new Dictionary<ServiceId, Available<SemanticVersion?>> { [id] = new(highest, null) });
        ServiceStatus old = new ServiceStatus(entry, ServiceState.Running, installed, "id");

        Assert.Equal(latest, ServiceUpdates.Update(result, old).ToString());
        Assert.Null(ServiceUpdates.Update(result, old with { Version = latest }));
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
