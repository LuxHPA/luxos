using LuxOs.Panel.Catalog;
using LuxOs.Panel.Graphics;
using LuxOs.Panel.Storage;

namespace LuxOs.Panel.Setup;

/// <summary>
/// The configuration of the appliance the first setup leaves, kept with its data
/// </summary>
/// <param name="SetupComplete">Whether the first setup is complete</param>
/// <param name="HostName">Its host name, as <c>lux-living-room</c></param>
/// <param name="Layout">The key of its layout</param>
/// <param name="MediaServer">Its media server</param>
/// <param name="TimeZone">Its time zone, by its IANA name</param>
/// <param name="Graphics">The graphics card LuxDSP is given, none for the processor</param>
/// <param name="Music">The sources of the music</param>
/// <param name="MusicShareUser">The user of the share of the local music on the home network, none when not shared</param>
/// <param name="Name">Its name, as typed, as <c>Living room</c></param>
public sealed record ApplianceSettings(
    bool SetupComplete,
    string? HostName,
    string? Layout,
    ServiceId? MediaServer,
    string? TimeZone,
    GraphicsAssignment? Graphics,
    IReadOnlyList<MusicLocation>? Music = null,
    string? MusicShareUser = null,
    string? Name = null)
{
    #region Properties

    /// <summary>
    /// The settings of an appliance never set up
    /// </summary>
    public static ApplianceSettings Initial { get; } = new ApplianceSettings(false, null, null, null, null, null);

    #endregion
}
