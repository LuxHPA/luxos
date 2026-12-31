using System.Text.RegularExpressions;
using LuxOs.Panel.Configuration;

namespace LuxOs.Panel.Catalog;

/// <summary>
/// Jellyfin: its library, its accounts and its cache in its data
/// </summary>
/// <param name="options">The settings of the panel</param>
public sealed partial class JellyfinBlueprint(PanelOptions options) : MediaServerBlueprint(options, "jellyfin")
{
    #region Constants

    /// <summary>
    /// The port of its web interface on the host, which LuxDSP uses too
    /// </summary>
    public const ushort WebPort = 8096;

    #endregion

    #region Private methods

    /// <summary>
    /// The release tags: <c>major.minor</c>
    /// </summary>
    /// <returns>The expression</returns>
    [GeneratedRegex(@"^([0-9]+)\.([0-9]+)\z")]
    private static partial Regex Tags();

    #endregion

    #region Properties

    /// <inheritdoc />
    public override string Repository => "jellyfin/jellyfin";

    /// <inheritdoc />
    public override Regex ReleaseTags => Tags();

    /// <inheritdoc />
    public override string ContainerName => "jellyfin";

    /// <inheritdoc />
    protected override IReadOnlyDictionary<string, string> Folders { get; } = new Dictionary<string, string>
    {
        ["config"] = "/config",
        ["cache"] = "/cache",
    };

    #endregion
}
