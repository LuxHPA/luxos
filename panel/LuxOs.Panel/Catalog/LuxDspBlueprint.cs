using Docker.DotNet.Models;
using LuxOs.Panel.Configuration;
using LuxOs.Panel.Graphics;
using LuxOs.Panel.Setup;

namespace LuxOs.Panel.Catalog;

/// <summary>
/// LuxDSP, listening on all the addresses of the host, with Caddy on the same host as its trusted proxy, and with the
/// graphics card of the appliance configuration: an NVIDIA card through its CDI device, an Intel or AMD card through its
/// render node and the group that owns it
/// </summary>
/// <param name="options">The settings of the panel</param>
/// <param name="appliance">The configuration of the appliance</param>
public sealed class LuxDspBlueprint(PanelOptions options, ApplianceStore appliance) : ContainerBlueprint(options, "luxdsp")
{
    #region Protected methods

    /// <inheritdoc />
    protected override IReadOnlyDictionary<string, string> Environment() => new Dictionary<string, string>
    {
        ["LUXDSP_BIND"] = $"0.0.0.0:{this.Options.LuxDspPort}",
        ["LUXDSP_DATA_DIR"] = "/data",
        ["LUXDSP_TRUSTED_PROXIES"] = "127.0.0.1,::1",
    };

    /// <inheritdoc />
    protected override IEnumerable<string> Binds() => [$"{this.DataFolder}:/data"];

    /// <inheritdoc />
    protected override void AddDevices(HostConfig host)
    {
        switch (appliance.Current.Graphics)
        {
            case GraphicsAssignment { CdiDevice: string cdi }:
                host.DeviceRequests = [new DeviceRequest { Driver = "cdi", DeviceIDs = [cdi] }];
                break;
            case GraphicsAssignment { RenderNode: string node, RenderGroup: int group }:
                host.Devices = [new DeviceMapping { PathOnHost = node, PathInContainer = node, CgroupPermissions = "rwm" }];
                host.GroupAdd = [group.ToString(System.Globalization.CultureInfo.InvariantCulture)];
                break;
        }
    }

    #endregion

    #region Properties

    /// <inheritdoc />
    public override string Repository => "ghcr.io/luxhpa/luxdsp";

    /// <inheritdoc />
    public override string ContainerName => "luxdsp";

    #endregion
}
