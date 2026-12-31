using LuxOs.Panel.Configuration;

namespace LuxOs.Panel.Catalog;

/// <summary>
/// Lyrion Music Server: its configuration and playlists in its data
/// </summary>
/// <param name="options">The settings of the panel</param>
public sealed class LmsBlueprint(PanelOptions options) : MediaServerBlueprint(options, "lms")
{
    #region Constants

    /// <summary>
    /// The port of its web interface on the host, which also takes its commands
    /// </summary>
    public const ushort WebPort = 9000;

    #endregion

    #region Properties

    /// <inheritdoc />
    public override string Repository => "lmscommunity/lyrionmusicserver";

    /// <inheritdoc />
    public override string ContainerName => "lms";

    /// <inheritdoc />
    protected override IReadOnlyDictionary<string, string> Folders { get; } = new Dictionary<string, string>
    {
        ["config"] = "/config",
        ["playlist"] = "/playlist",
    };

    #endregion
}
