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

    #region Properties

    /// <inheritdoc />
    public override string Repository => "ghcr.io/roonlabs/roonserver";

    /// <inheritdoc />
    public override string? FixedTag => "latest";

    /// <inheritdoc />
    public override string ContainerName => "roonserver";

    #endregion
}
