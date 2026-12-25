using LuxOs.Panel.Setup;

namespace LuxOs.Panel.Sound;

/// <summary>
/// The sound card of the appliance: the one in use, the one its EEPROM tells and those that can take its place
/// </summary>
/// <param name="host">The sound card of the host</param>
/// <param name="appliance">The configuration of the appliance, with the card chosen</param>
public sealed class SoundCards(ISoundCardHost host, ApplianceStore appliance)
{
    #region Public methods

    /// <summary>
    /// Reads the board and the card in use
    /// </summary>
    /// <param name="cancellation">Cancels the reading</param>
    /// <returns>The state</returns>
    public async Task<SoundCardState> ReadAsync(CancellationToken cancellation)
    {
        SoundBoard board = host.Board();
        List<SoundCard> cards = SoundCardCatalog.Cards.Where(card => card.WorksOn(board.Model)).ToList();
        return new SoundCardState(SoundChoice.Parse(await host.LinesAsync(cancellation), appliance.Current.SoundCard, cards), board, cards);
    }

    /// <summary>
    /// Sets the sound output, which takes effect at the next restart
    /// </summary>
    /// <param name="choice">The output</param>
    /// <param name="cancellation">Cancels the writing on the host</param>
    /// <returns>A task that completes when the host and the configuration have the choice</returns>
    public async Task SetAsync(SoundChoice choice, CancellationToken cancellation)
    {
        await host.SetLinesAsync(choice.Lines, cancellation);
        await appliance.UpdateAsync(settings => settings with { SoundCard = choice.Card?.Title });
    }

    #endregion
}

/// <summary>
/// The sound card of the appliance at a reading
/// </summary>
/// <param name="Current">The output in use</param>
/// <param name="Board">The board</param>
/// <param name="Cards">The cards that work on the board</param>
public sealed record SoundCardState(SoundChoice Current, SoundBoard Board, IReadOnlyList<SoundCard> Cards)
{
    #region Properties

    /// <summary>
    /// The cards the EEPROM can belong to: more than one when their maker gave them the same
    /// </summary>
    public IReadOnlyList<SoundCard> Detected { get; } = Cards.Where(card => card.Matches(Board)).ToList();

    /// <summary>
    /// The output to propose: the one in use, or the card detected while none is set; <see langword="null"/> when the
    /// EEPROM belongs to more than one card
    /// </summary>
    public SoundChoice? Proposed => this.Current != SoundChoice.None
        ? this.Current
        : this.Detected.Count switch
        {
            0 => SoundChoice.None,
            1 => SoundChoice.Of(this.Detected[0]),
            _ => null,
        };

    #endregion
}
