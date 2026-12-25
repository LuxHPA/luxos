namespace LuxOs.Panel.Sound;

/// <summary>
/// The sound card of the host: its board and the lines of <c>config.txt</c> that set the card
/// </summary>
public interface ISoundCardHost
{
    #region Methods

    /// <summary>
    /// Reads the board
    /// </summary>
    /// <returns>The board, with the EEPROM of the card on it</returns>
    SoundBoard Board();

    /// <summary>
    /// The lines in use
    /// </summary>
    /// <param name="cancellation">Cancels the reading</param>
    /// <returns>The lines, empty when no card is set</returns>
    Task<string> LinesAsync(CancellationToken cancellation);

    /// <summary>
    /// Sets the lines, which take effect at the next restart
    /// </summary>
    /// <param name="lines">The lines, empty for no card</param>
    /// <param name="cancellation">Cancels the writing</param>
    /// <returns>A task that completes when the lines are written</returns>
    Task SetLinesAsync(string lines, CancellationToken cancellation);

    #endregion
}
