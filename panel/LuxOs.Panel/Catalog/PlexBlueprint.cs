using System.Text.RegularExpressions;
using LuxOs.Panel.Configuration;

namespace LuxOs.Panel.Catalog;

/// <summary>
/// Plex Media Server: its library and the files of its transcoder in its data
/// </summary>
/// <param name="options">The settings of the panel</param>
public sealed partial class PlexBlueprint(PanelOptions options) : MediaServerBlueprint(options, "plex")
{
    #region Constants

    /// <summary>
    /// The port of its web interface on the host, which LuxDSP uses too
    /// </summary>
    public const ushort WebPort = 32400;

    #endregion

    #region Private methods

    /// <summary>
    /// The release tags: <c>major.minor.patch.build-commit</c>
    /// </summary>
    /// <returns>The expression</returns>
    [GeneratedRegex(@"^([0-9]+)\.([0-9]+)\.([0-9]+)\.([0-9]+)-[0-9a-f]+\z")]
    private static partial Regex Tags();

    #endregion

    #region Properties

    /// <inheritdoc />
    public override string Repository => "plexinc/pms-docker";

    /// <inheritdoc />
    public override Regex ReleaseTags => Tags();

    /// <inheritdoc />
    public override string ContainerName => "plex";

    /// <inheritdoc />
    protected override IReadOnlyDictionary<string, string> Folders { get; } = new Dictionary<string, string>
    {
        ["config"] = "/config",
        ["transcode"] = "/transcode",
    };

    #endregion
}
