using Microsoft.Extensions.Options;

namespace LuxOs.Panel.Configuration;

/// <summary>
/// The pages the appliance has: one that runs LuxPlayer alone has the sound card in place of the music, the backups and
/// the remote access
/// </summary>
/// <param name="options">The settings of the panel, with what the appliance runs</param>
public sealed class AppliancePages(IOptions<PanelOptions> options)
{
    #region Constants

    /// <summary>
    /// The address of the music
    /// </summary>
    public const string Music = "music";

    /// <summary>
    /// The address of the backups
    /// </summary>
    public const string Backup = "backup";

    /// <summary>
    /// The address of the settings of the remote access
    /// </summary>
    public const string RemoteAccess = "settings/remote";

    /// <summary>
    /// The address of the settings of the sound card
    /// </summary>
    public const string SoundCard = "settings/sound-card";

    #endregion

    #region Fields

    /// <summary>
    /// The addresses the appliance does without
    /// </summary>
    private readonly IReadOnlyList<string> _absent = options.Value.PlayerOnly ? [Music, Backup, RemoteAccess] : [SoundCard];

    #endregion

    #region Public methods

    /// <summary>
    /// Whether the appliance has a page
    /// </summary>
    /// <param name="address">Its address, from the root of the panel</param>
    /// <returns>Whether neither the page nor the one above it is absent</returns>
    public bool Has(string address) => !this._absent.Any(absent => $"{address}/".StartsWith($"{absent}/", StringComparison.OrdinalIgnoreCase));

    #endregion
}
