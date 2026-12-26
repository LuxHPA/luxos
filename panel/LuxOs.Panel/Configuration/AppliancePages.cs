using LuxOs.Panel.HostSystem;

namespace LuxOs.Panel.Configuration;

/// <summary>
/// The pages the appliance has: all of them, with that of the sound card on a board that sets one
/// </summary>
/// <param name="platform">The machine of the appliance</param>
public sealed class AppliancePages(HostPlatform platform)
{
    #region Constants

    /// <summary>
    /// The address of the settings of the sound card
    /// </summary>
    public const string SoundCard = "settings/sound-card";

    #endregion

    #region Public methods

    /// <summary>
    /// Whether the appliance has a page
    /// </summary>
    /// <param name="address">Its address, from the root of the panel</param>
    /// <returns>Whether it does</returns>
    public bool Has(string address) => platform.BoardSoundCard || !address.TrimEnd('/').Equals(SoundCard, StringComparison.OrdinalIgnoreCase);

    #endregion
}
