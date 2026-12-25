using LuxOs.Panel.Sound;
using Microsoft.Extensions.Localization;

namespace LuxOs.Panel.Localization;

/// <summary>
/// The sound output as the pages tell it
/// </summary>
public static class SoundTexts
{
    #region Constants

    /// <summary>
    /// The name of the HDMI output
    /// </summary>
    public const string Hdmi = "HDMI";

    #endregion

    #region Public methods

    /// <summary>
    /// The name of a sound output
    /// </summary>
    /// <param name="texts">The texts of the interface</param>
    /// <param name="choice">The output</param>
    /// <returns>The card, HDMI, none, or the lines typed by hand</returns>
    public static string SoundOutput(this IStringLocalizer<Strings> texts, SoundChoice choice) =>
        choice.Card is SoundCard card ? card.Title
        : choice == SoundChoice.None ? texts["sound.none"]
        : choice == SoundChoice.Hdmi ? Hdmi
        : choice.Lines.Replace("\n", " · ");

    #endregion
}
