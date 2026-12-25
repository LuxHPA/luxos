using System.Text.RegularExpressions;
using LuxOs.Panel.Sound;

namespace LuxOs.Panel.Tests;

/// <summary>
/// The sound cards: the catalog, the detection from the device tree and the lines of <c>config.txt</c>
/// </summary>
public sealed partial class SoundCardTests : IDisposable
{
    #region Fields

    /// <summary>
    /// The folder that stands for the device tree
    /// </summary>
    private readonly string _deviceTree = Directory.CreateTempSubdirectory("device-tree").FullName;

    #endregion

    #region Public methods

    /// <summary>
    /// On each board a title is one card, and its lines are ones the firmware takes, which reads 98 characters of each
    /// </summary>
    /// <param name="model">The board</param>
    [Theory]
    [InlineData(BoardModel.Pi3)]
    [InlineData(BoardModel.Pi4)]
    [InlineData(BoardModel.Pi5)]
    [InlineData(BoardModel.Zero2W)]
    public void CatalogHasOneCardForEachTitle(BoardModel model)
    {
        List<SoundCard> cards = Cards(model);

        Assert.NotEmpty(cards);
        Assert.Equal(cards.Count, cards.Select(card => card.Title).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(cards, card =>
        {
            string[] lines = SoundChoice.Of(card).Lines.Split('\n');
            Assert.Equal(["force_eeprom_read=0", lines[^1]], lines);
            Assert.Matches(OverlayLine(), lines[^1]);
            Assert.True(lines[^1].Length <= 98);
        });
    }

    /// <summary>
    /// A card is chosen from its EEPROM, whose texts end with a NUL
    /// </summary>
    [Fact]
    public void EepromProposesItsCard()
    {
        this.Board("Raspberry Pi 4 Model B Rev 1.4", "HiFiBerry", "Digi2 Pro");

        Assert.Equal("HiFiBerry Digi2 Pro", this.State(string.Empty).Proposed?.Card?.Title);
    }

    /// <summary>
    /// The EEPROM the cards of a maker share leaves the choice among them; no card is proposed without one
    /// </summary>
    [Fact]
    public void SharedEepromLeavesTheChoice()
    {
        this.Board("Raspberry Pi 4 Model B Rev 1.4", "HiFiBerry", "DAC+");
        SoundCardState shared = this.State(string.Empty);
        Directory.Delete(Path.Combine(this._deviceTree, "hat"), true);

        Assert.Null(shared.Proposed);
        Assert.Equal(["HiFiBerry DAC+ Standard / Amp2", "HiFiBerry DAC+ Pro"], shared.Detected.Select(card => card.Title));
        Assert.Equal(SoundChoice.None, this.State(string.Empty).Proposed);
    }

    /// <summary>
    /// A board is known by its name, the keyboards and the modules as the board inside them
    /// </summary>
    /// <param name="name">The name in the device tree</param>
    /// <param name="expected">The model</param>
    [Theory]
    [InlineData("Raspberry Pi 3 Model B Plus Rev 1.3", BoardModel.Pi3)]
    [InlineData("Raspberry Pi 400 Rev 1.0", BoardModel.Pi4)]
    [InlineData("Raspberry Pi Compute Module 5 Rev 1.0", BoardModel.Pi5)]
    [InlineData("Raspberry Pi Zero 2 W Rev 1.0", BoardModel.Zero2W)]
    [InlineData("Raspberry Pi Zero W Rev 1.1", null)]
    [InlineData(null, null)]
    public void BoardIsKnownByItsName(string? name, BoardModel? expected)
    {
        Assert.Equal(expected, SoundBoard.ParseModel(name));
    }

    /// <summary>
    /// The lines written give back their choice: the card chosen among those with the same lines, HDMI, none, or the text
    /// typed by hand
    /// </summary>
    [Fact]
    public void LinesGiveBackTheirChoice()
    {
        List<SoundCard> cards = Cards(BoardModel.Pi5);

        Assert.All(cards, card => Assert.Equal(card, SoundChoice.Parse(SoundChoice.Of(card).Lines + "\n", card.Title, cards).Card));
        Assert.Equal(SoundChoice.None, SoundChoice.Parse("\n", "HiFiBerry DAC+ Pro", cards));
        Assert.Equal(SoundChoice.Hdmi, SoundChoice.Parse("dtoverlay=vc4-kms-v3d\n", null, cards));
        Assert.Equal(new SoundChoice("dtoverlay=my-dac,24db_digital_gain", null), SoundChoice.Parse("dtoverlay=my-dac,24db_digital_gain\n", "HiFiBerry DAC+ Pro", cards));
    }

    /// <summary>
    /// The lines more than one card has, with none chosen, stay a text
    /// </summary>
    [Fact]
    public void SharedLinesNameNoCard()
    {
        Assert.Null(SoundChoice.Parse("force_eeprom_read=0\ndtoverlay=hifiberry-dac\n", null, Cards(BoardModel.Pi4)).Card);
    }

    /// <inheritdoc />
    public void Dispose() => Directory.Delete(this._deviceTree, true);

    #endregion

    #region Private methods

    /// <summary>
    /// The cards of a board
    /// </summary>
    /// <param name="model">The board</param>
    /// <returns>The cards</returns>
    private static List<SoundCard> Cards(BoardModel? model) => SoundCardCatalog.Cards.Where(card => card.WorksOn(model)).ToList();

    /// <summary>
    /// Writes the device tree of a board with a card
    /// </summary>
    /// <param name="model">The name of the board</param>
    /// <param name="vendor">The maker in the EEPROM</param>
    /// <param name="product">The product in the EEPROM</param>
    private void Board(string model, string vendor, string product)
    {
        string hat = Directory.CreateDirectory(Path.Combine(this._deviceTree, "hat")).FullName;
        File.WriteAllText(Path.Combine(this._deviceTree, "model"), $"{model}\0");
        File.WriteAllText(Path.Combine(hat, "vendor"), $"{vendor}\0");
        File.WriteAllText(Path.Combine(hat, "product"), $"{product}\0");
    }

    /// <summary>
    /// The sound card of the board of the device tree
    /// </summary>
    /// <param name="lines">The lines in use</param>
    /// <returns>The state</returns>
    private SoundCardState State(string lines)
    {
        SoundBoard board = SoundBoard.Read(this._deviceTree);
        List<SoundCard> cards = Cards(board.Model);
        return new SoundCardState(SoundChoice.Parse(lines, null, cards), board, cards);
    }

    /// <summary>
    /// A line of an overlay with its parameters
    /// </summary>
    /// <returns>The pattern</returns>
    [GeneratedRegex(@"^dtoverlay=[a-z0-9-]+(,[a-z0-9_]+(=[a-z0-9_]+)?)*$")]
    private static partial Regex OverlayLine();

    #endregion
}
