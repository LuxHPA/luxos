namespace LuxOs.Panel.Sound;

/// <summary>
/// A sound card (HAT) of the catalog
/// </summary>
/// <param name="Vendor">Its maker</param>
/// <param name="Name">Its name, or the names of the cards that work the same way</param>
/// <param name="Overlay">The overlay of the firmware that drives it</param>
/// <param name="Parameters">The parameters of the overlay, if it needs any</param>
/// <param name="Models">The boards it is for, all of them when not given</param>
/// <param name="EepromVendor">The maker its EEPROM names, when it matters</param>
/// <param name="EepromProducts">The products its EEPROM can name, for a card that has one</param>
public sealed record SoundCard(
    string Vendor,
    string Name,
    string Overlay,
    IReadOnlyList<string>? Parameters = null,
    IReadOnlyList<BoardModel>? Models = null,
    string? EepromVendor = null,
    IReadOnlyList<string>? EepromProducts = null)
{
    #region Public methods

    /// <summary>
    /// Whether the card works on a board
    /// </summary>
    /// <param name="model">The model of the board, when it is known</param>
    /// <returns>Whether it does</returns>
    public bool WorksOn(BoardModel? model) => this.Models is null || (model is BoardModel known && this.Models.Contains(known));

    /// <summary>
    /// Whether the EEPROM a board read can be the one of this card
    /// </summary>
    /// <param name="board">The board</param>
    /// <returns>Whether it can</returns>
    public bool Matches(SoundBoard board) =>
        board.EepromProduct is string product
        && this.EepromProducts?.Contains(product, StringComparer.OrdinalIgnoreCase) == true
        && (this.EepromVendor is null || this.EepromVendor.Equals(board.EepromVendor, StringComparison.OrdinalIgnoreCase));

    #endregion

    #region Properties

    /// <summary>
    /// The maker and the name, one card for each on a board
    /// </summary>
    public string Title => $"{this.Vendor} {this.Name}";

    #endregion
}
