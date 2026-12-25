using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace LuxOs.Panel.Sound;

/// <summary>
/// The board of the appliance as the device tree describes it: its model, and what the EEPROM of the card on it says,
/// which the firmware reads while no card is set
/// </summary>
/// <param name="Model">The model of the board, when it is one of those the catalog tells apart</param>
/// <param name="EepromVendor">The maker in the EEPROM</param>
/// <param name="EepromProduct">The product in the EEPROM</param>
public sealed partial record SoundBoard(BoardModel? Model, string? EepromVendor, string? EepromProduct)
{
    #region Public methods

    /// <summary>
    /// Reads the board
    /// </summary>
    /// <param name="deviceTree">The folder of the device tree</param>
    /// <returns>The board</returns>
    public static SoundBoard Read(string deviceTree) => new SoundBoard(
        ParseModel(Text(Path.Combine(deviceTree, "model"))),
        Text(Path.Combine(deviceTree, "hat", "vendor")),
        Text(Path.Combine(deviceTree, "hat", "product")));

    /// <summary>
    /// The model of a board by its name in the device tree
    /// </summary>
    /// <param name="name">The name, as <c>Raspberry Pi 4 Model B Rev 1.4</c> or <c>Raspberry Pi Compute Module 5 Rev 1.0</c></param>
    /// <returns>The model, or <see langword="null"/> for a board Lux OS does not run on</returns>
    public static BoardModel? ParseModel(string? name) => ModelPattern().Match(name ?? string.Empty).Groups["model"].Value switch
    {
        "Zero 2" => BoardModel.Zero2W,
        "3" => BoardModel.Pi3,
        "4" => BoardModel.Pi4,
        "5" => BoardModel.Pi5,
        _ => null,
    };

    #endregion

    #region Private methods

    /// <summary>
    /// The text of a property of the device tree, which ends with a NUL
    /// </summary>
    /// <param name="file">The file of the property</param>
    /// <returns>The text, or <see langword="null"/> when the board does not have the property</returns>
    private static string? Text(string file) => File.Exists(file) ? File.ReadAllText(file).TrimEnd('\0').Trim() : null;

    /// <summary>
    /// The number of the board in its name; the keyboards, as the 400 and the 500, count as the board inside them
    /// </summary>
    /// <returns>The pattern</returns>
    [GeneratedRegex(@"^Raspberry Pi (Compute Module )?(?<model>Zero 2|\d)")]
    private static partial Regex ModelPattern();

    #endregion

    #region Properties

    /// <summary>
    /// What the EEPROM says, in a line, or <see langword="null"/> without a card that has one
    /// </summary>
    public string? Eeprom => this.EepromProduct is null ? null : $"{this.EepromVendor} {this.EepromProduct}".Trim();

    #endregion
}

/// <summary>
/// The models of the Raspberry Pi the sound cards tell apart
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<BoardModel>))]
public enum BoardModel
{
    /// <summary>
    /// Raspberry Pi 3
    /// </summary>
    Pi3,

    /// <summary>
    /// Raspberry Pi 4
    /// </summary>
    Pi4,

    /// <summary>
    /// Raspberry Pi 5
    /// </summary>
    Pi5,

    /// <summary>
    /// Raspberry Pi Zero 2 W
    /// </summary>
    Zero2W,
}
