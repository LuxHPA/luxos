using LuxOs.Panel.Configuration;

namespace LuxOs.Panel.Catalog;

/// <summary>
/// Roon Server, from the image of Roon Labs: the image downloads Roon Server into its data on the first start, and Roon
/// Server updates itself there
/// </summary>
/// <param name="options">The settings of the panel</param>
public sealed class RoonBlueprint(PanelOptions options) : MediaServerBlueprint(options, "roon")
{
    #region Properties

    /// <inheritdoc />
    public override string Repository => "ghcr.io/roonlabs/roonserver";

    /// <inheritdoc />
    public override string ContainerName => "roonserver";

    /// <inheritdoc />
    protected override IReadOnlyDictionary<string, string> Folders { get; } = new Dictionary<string, string>
    {
        [string.Empty] = "/Roon",
    };

    /// <inheritdoc />
    protected override string MusicFolder => "/Music";

    #endregion
}
