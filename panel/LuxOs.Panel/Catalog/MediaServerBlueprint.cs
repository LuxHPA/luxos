using LuxOs.Panel.Configuration;

namespace LuxOs.Panel.Catalog;

/// <summary>
/// A media server: in the time zone of the appliance, with the music read only and its sources mounted in it after the
/// start of the container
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

    /// <summary>
    /// The mount of the music
    /// </summary>
    /// <param name="folder">The folder of the music in the container</param>
    /// <returns>The mount, as <c>host:container:options</c></returns>
    protected string Music(string folder) => $"{this.Options.MusicPath}:{folder}:ro,rslave";

    #endregion
}
