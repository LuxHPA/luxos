namespace LuxOs.Panel.Sound;

/// <summary>
/// The sound output of the board: a card, HDMI, none, or lines typed by hand
/// </summary>
/// <param name="Lines">Its lines in <c>config.txt</c>, empty for none</param>
/// <param name="Card">Its card, for a card of the catalog</param>
public sealed record SoundChoice(string Lines, SoundCard? Card)
{
    #region Public methods

    /// <summary>
    /// A card: its EEPROM is left unread, so that its overlay is the only one
    /// </summary>
    /// <param name="card">The card</param>
    /// <returns>The choice</returns>
    public static SoundChoice Of(SoundCard card) =>
        new SoundChoice($"force_eeprom_read=0\ndtoverlay={string.Join(',', [card.Overlay, .. card.Parameters ?? []])}", card);

    /// <summary>
    /// The choice the lines in use come from
    /// </summary>
    /// <param name="lines">The lines</param>
    /// <param name="chosen">The title of the card chosen last, which tells apart the cards with the same lines</param>
    /// <param name="cards">The cards of the board</param>
    /// <returns>The choice, without a card when the lines are those of none, or of more than one and none was chosen</returns>
    public static SoundChoice Parse(string lines, string? chosen, IEnumerable<SoundCard> cards)
    {
        string text = string.Join('\n', lines.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        List<SoundChoice> matching = cards.Select(Of).Where(choice => choice.Lines == text).ToList();
        return matching.FirstOrDefault(choice => choice.Card!.Title == chosen)
            ?? (matching.Count == 1 ? matching[0] : new SoundChoice(text, null));
    }

    #endregion

    #region Properties

    /// <summary>
    /// No card: USB DACs and the headphone jack
    /// </summary>
    public static SoundChoice None { get; } = new SoundChoice(string.Empty, null);

    /// <summary>
    /// The HDMI output, with the video driver that carries its audio
    /// </summary>
    public static SoundChoice Hdmi { get; } = new SoundChoice("dtoverlay=vc4-kms-v3d", null);

    #endregion
}
