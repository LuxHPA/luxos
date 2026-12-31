using LuxOs.Panel.Configuration;

namespace LuxOs.Panel.Catalog;

/// <summary>
/// Navidrome: its library and its accounts in its data. Its image has no time zones, and takes those of the host
/// </summary>
/// <param name="options">The settings of the panel</param>
public sealed class NavidromeBlueprint(PanelOptions options) : MediaServerBlueprint(options, "navidrome")
{
    #region Constants

    /// <summary>
    /// The port of its web interface on the host, which LuxDSP uses too
    /// </summary>
    public const ushort WebPort = 4533;

    #endregion

    #region Protected methods

    /// <inheritdoc />
    protected override IEnumerable<string> Binds() => base.Binds().Append("/usr/share/zoneinfo:/usr/share/zoneinfo:ro");

    #endregion

    #region Properties

    /// <inheritdoc />
    public override string Repository => "deluan/navidrome";

    /// <inheritdoc />
    public override string ContainerName => "navidrome";

    /// <inheritdoc />
    protected override IReadOnlyDictionary<string, string> Folders { get; } = new Dictionary<string, string>
    {
        [string.Empty] = "/data",
    };

    #endregion
}
