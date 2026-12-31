using LuxOs.Panel.Configuration;

namespace LuxOs.Panel.Catalog;

/// <summary>
/// A media server: in the time zone of the appliance, with the folders of its data, and with the music read only and
/// its sources mounted in it after the start of the container
/// </summary>
/// <param name="options">The settings of the panel</param>
/// <param name="folder">The folder of the data of the media server, under the data root</param>
public abstract class MediaServerBlueprint(PanelOptions options, string folder) : ContainerBlueprint(options, folder)
{
    #region Constants

    /// <summary>
    /// The variable with the time zone
    /// </summary>
    private const string TimeZoneVariable = "TZ";

    #endregion

    #region Public methods

    /// <inheritdoc />
    public override void Prepare()
    {
        foreach (string folder in this.Folders.Keys)
            Directory.CreateDirectory(Path.Combine(this.DataFolder, folder));
    }

    /// <summary>
    /// Whether a container of the media server has the time zone of the appliance
    /// </summary>
    /// <param name="variables">The variables of the container, as <c>NAME=value</c></param>
    /// <returns>Whether it has it</returns>
    public bool HasTimeZone(IEnumerable<string> variables) => variables.Contains($"{TimeZoneVariable}={this.Options.TimeZone}");

    #endregion

    #region Protected methods

    /// <inheritdoc />
    protected override IReadOnlyDictionary<string, string> Environment() => new Dictionary<string, string>
    {
        [TimeZoneVariable] = this.Options.TimeZone,
    };

    /// <inheritdoc />
    protected override IEnumerable<string> Binds() =>
    [
        .. this.Folders.Select(folder => $"{Path.Combine(this.DataFolder, folder.Key)}:{folder.Value}"),
        $"{this.Options.MusicPath}:{this.MusicFolder}:ro,rslave",
    ];

    #endregion

    #region Properties

    /// <summary>
    /// The folders of the container by the folder of its data each one is on, whose name is empty for the data itself
    /// </summary>
    protected abstract IReadOnlyDictionary<string, string> Folders { get; }

    /// <summary>
    /// The folder of the music in the container
    /// </summary>
    protected virtual string MusicFolder => "/music";

    #endregion
}
