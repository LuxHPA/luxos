using LuxOs.Panel.Configuration;

namespace LuxOs.Panel.Catalog;

/// <summary>
/// Roon Server, from the image of Roon Labs: the image downloads Roon Server into its data on the first start, and Roon
/// Server updates itself there. The music is read only, with the sources mounted in it after the start of the container
/// </summary>
/// <param name="options">The settings of the panel</param>
public sealed class RoonBlueprint(PanelOptions options) : ContainerBlueprint(options, "roon")
{
    #region Protected methods

    /// <inheritdoc />
    protected override IReadOnlyDictionary<string, string> Environment() => new Dictionary<string, string>
    {
        ["TZ"] = this.Options.TimeZone,
    };

    /// <inheritdoc />
    protected override IEnumerable<string> Binds() =>
    [
        $"{this.DataFolder}:/Roon",
        $"{this.Options.MusicPath}:/Music:ro,rslave",
    ];

    #endregion

    #region Public methods

    /// <summary>
    /// The version of Roon Server the container downloaded into its data, as its <c>VERSION</c> file names it on its
    /// second line, as <c>2.0 (build 1490) production</c>, without the channel
    /// </summary>
    /// <param name="tag">The tag of the image, which tells no version</param>
    /// <returns>The version, none before Roon Server is downloaded</returns>
    public override string? VersionOf(string tag)
    {
        string file = Path.Combine(this.DataFolder, "app", "RoonServer", "VERSION");
        if (!File.Exists(file) || File.ReadLines(file).Skip(1).FirstOrDefault()?.Trim() is not { Length: > 0 } line)
            return null;
        int build = line.IndexOf(')', StringComparison.Ordinal);
        return build < 0 ? line : line[..(build + 1)];
    }

    #endregion

    #region Properties

    /// <inheritdoc />
    public override string Repository => "ghcr.io/roonlabs/roonserver";

    /// <inheritdoc />
    public override string? FixedTag => "latest";

    /// <inheritdoc />
    public override string ContainerName => "roonserver";

    #endregion
}
