using System.Runtime.InteropServices;
using Docker.DotNet.Models;
using LuxOs.Panel.Configuration;
using LuxOs.Panel.Graphics;
using LuxOs.Panel.HostSystem;
using LuxOs.Panel.Setup;

namespace LuxOs.Panel.Catalog;

/// <summary>
/// LuxDSP, with Caddy on the same host as its trusted proxy, and with the graphics card of the appliance configuration:
/// an NVIDIA card through its CDI device, an Intel or AMD card through its render node and the group that owns it. On a
/// Raspberry Pi it always has the GPU of the board, through the folder of the graphics devices, empty on a board without
/// one
/// </summary>
/// <param name="options">The settings of the panel</param>
/// <param name="appliance">The configuration of the appliance</param>
/// <param name="platform">The machine of the appliance</param>
public sealed class LuxDspBlueprint(PanelOptions options, ApplianceStore appliance, HostPlatform platform) : LuxBlueprint(options, "luxdsp", options.LuxDspPort)
{
    #region Constants

    /// <summary>
    /// The folder of the graphics devices
    /// </summary>
    private const string GraphicsFolder = "/dev/dri";

    /// <summary>
    /// The access to the graphics devices, by their major number
    /// </summary>
    private const string GraphicsDevicesRule = "c 226:* rwm";

    #endregion

    #region Protected methods

    /// <inheritdoc />
    protected override void AddVariables(Dictionary<string, string> variables) => variables["LUXDSP_TRUSTED_PROXIES"] = "127.0.0.1,::1";

    /// <inheritdoc />
    protected override IEnumerable<string> Binds() =>
        this.BoardGraphics ? [.. base.Binds(), $"{GraphicsFolder}:{GraphicsFolder}"] : base.Binds();

    /// <inheritdoc />
    protected override void AddDevices(HostConfig host)
    {
        if (this.BoardGraphics)
            host.DeviceCgroupRules = [GraphicsDevicesRule];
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

    /// <summary>
    /// Whether the graphics are those of the board: the machine is a Raspberry Pi
    /// </summary>
    private bool BoardGraphics => platform.Architecture == Architecture.Arm64;

    #endregion
}
