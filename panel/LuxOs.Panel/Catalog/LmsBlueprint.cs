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

    #region Public methods

    /// <inheritdoc />
    public override void Prepare()
    {
        Directory.CreateDirectory(Path.Combine(this.DataFolder, "config"));
        Directory.CreateDirectory(Path.Combine(this.DataFolder, "playlist"));
    }

    #endregion

    #region Protected methods

    /// <inheritdoc />
    protected override IEnumerable<string> Binds() =>
    [
        $"{Path.Combine(this.DataFolder, "config")}:/config",
        $"{Path.Combine(this.DataFolder, "playlist")}:/playlist",
        this.Music("/music"),
    ];

    #endregion

    #region Properties

    /// <inheritdoc />
    public override string Repository => "lmscommunity/lyrionmusicserver";

    /// <inheritdoc />
    public override string ContainerName => "lms";

    #endregion
}
