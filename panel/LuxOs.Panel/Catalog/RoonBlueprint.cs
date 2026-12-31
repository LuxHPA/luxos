using LuxOs.Panel.Configuration;

namespace LuxOs.Panel.Catalog;

/// <summary>
/// Roon Server, from the image of Roon Labs: the image downloads Roon Server into its data on the first start, and Roon
/// Server updates itself there
/// </summary>
/// <param name="options">The settings of the panel</param>
public sealed class RoonBlueprint(PanelOptions options) : MediaServerBlueprint(options, "roon")
{
    #region Protected methods

    /// <inheritdoc />
    protected override IEnumerable<string> Binds() =>
    [
        $"{this.DataFolder}:/Roon",
        this.Music("/Music"),
    ];

    #endregion

    #region Properties

    /// <inheritdoc />
    public override string Repository => "ghcr.io/roonlabs/roonserver";

    /// <inheritdoc />
    public override string ContainerName => "roonserver";

    #endregion
}
