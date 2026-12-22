using LuxOs.Panel.Configuration;

namespace LuxOs.Panel.Catalog;

/// <summary>
/// Lyrion Music Server: its configuration and playlists in its data, the music read only, with the sources mounted in it
/// after the start of the container
/// </summary>
/// <param name="options">The settings of the panel</param>
public sealed class LmsBlueprint(PanelOptions options) : ContainerBlueprint(options, "lms")
{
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
    protected override IReadOnlyDictionary<string, string> Environment() => new Dictionary<string, string>
    {
        ["TZ"] = this.Options.TimeZone,
    };

    /// <inheritdoc />
    protected override IEnumerable<string> Binds() =>
    [
        $"{Path.Combine(this.DataFolder, "config")}:/config",
        $"{Path.Combine(this.DataFolder, "playlist")}:/playlist",
        $"{this.Options.MusicPath}:/music:ro,rslave",
    ];

    #endregion

    #region Properties

    /// <inheritdoc />
    public override string Repository => "lmscommunity/lyrionmusicserver";

    /// <inheritdoc />
    public override string ContainerName => "lms";

    #endregion
}
