using System.Globalization;

namespace LuxOs.Panel.Graphics;

/// <summary>
/// A graphics card of the host with a render node, which LuxDSP can drive through Vulkan
/// </summary>
/// <param name="Slot">Its PCI address, as <c>0000:01:00.0</c></param>
/// <param name="VendorId">The PCI id of its maker</param>
/// <param name="DeviceId">The PCI id of its model</param>
/// <param name="Name">Its name</param>
/// <param name="RenderNode">Its render node, as <c>/dev/dri/renderD128</c></param>
/// <param name="VideoMemoryBytes">Its own memory, when the driver tells it</param>
public sealed record GraphicsCard(string Slot, int VendorId, int DeviceId, string Name, string RenderNode, long? VideoMemoryBytes)
{
    #region Constants

    /// <summary>
    /// The PCI id of NVIDIA
    /// </summary>
    public const int NvidiaVendor = 0x10de;

    /// <summary>
    /// The PCI id of AMD
    /// </summary>
    public const int AmdVendor = 0x1002;

    /// <summary>
    /// The PCI id of Intel
    /// </summary>
    public const int IntelVendor = 0x8086;

    /// <summary>
    /// The first PCI device id of NVIDIA Turing, the oldest NVIDIA family the system drives
    /// </summary>
    private const int FirstTuringDevice = 0x1e00;

    /// <summary>
    /// The PCI address of the graphics of Intel processors
    /// </summary>
    private const string IntelIntegratedSlot = "0000:00:02.0";

    /// <summary>
    /// The memory above which an AMD card has memory of its own rather than a share of the system memory
    /// </summary>
    private const long AmdDedicatedMemory = 2L * 1024 * 1024 * 1024;

    #endregion

    #region Public methods

    /// <summary>
    /// Reads a PCI id as sysfs writes it, as <c>0x10de</c>
    /// </summary>
    /// <param name="text">The text</param>
    /// <returns>The id</returns>
    public static int ParseId(string text) => int.Parse(text.Trim().AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);

    /// <summary>
    /// The name of a card from the line of <c>lspci -mm -s &lt;slot&gt;</c>: the marketing name in brackets when the
    /// model has one, as <c>GeForce RTX 3060</c>, otherwise the model, after the short name of the maker
    /// </summary>
    /// <param name="line">The line, as <c>01:00.0 "VGA compatible controller" "NVIDIA Corporation" "GA106 [GeForce RTX 3060]" ...</c></param>
    /// <returns>The name, or <see langword="null"/> when the line has no model</returns>
    public static string? NameFromLspci(string line)
    {
        List<string> fields = [];
        int index = 0;
        while ((index = line.IndexOf('"', index)) >= 0)
        {
            int end = line.IndexOf('"', index + 1);
            if (end < 0)
                break;
            fields.Add(line[(index + 1)..end]);
            index = end + 1;
        }
        if (fields.Count < 3)
            return null;

        string vendor = fields[1] switch
        {
            string maker when maker.StartsWith("NVIDIA", StringComparison.Ordinal) => "NVIDIA",
            string maker when maker.StartsWith("Advanced Micro Devices", StringComparison.Ordinal) => "AMD",
            string maker when maker.StartsWith("Intel", StringComparison.Ordinal) => "Intel",
            string maker => maker,
        };
        string model = fields[2];
        int open = model.LastIndexOf('[');
        int close = model.LastIndexOf(']');
        if (open >= 0 && close > open)
            model = model[(open + 1)..close];
        return $"{vendor} {model}";
    }

    #endregion

    #region Properties

    /// <summary>
    /// Whether the card is a card of its own rather than the graphics of the processor: NVIDIA always, Intel when not at
    /// the address of the graphics of the processor, AMD when it has memory of its own
    /// </summary>
    public bool Discrete => this.VendorId switch
    {
        NvidiaVendor => true,
        IntelVendor => this.Slot != IntelIntegratedSlot,
        AmdVendor => this.VideoMemoryBytes > AmdDedicatedMemory,
        _ => false,
    };

    /// <summary>
    /// Whether the system drives the card for LuxDSP: NVIDIA from Turing on, Intel and AMD always
    /// </summary>
    public bool Supported => this.VendorId switch
    {
        NvidiaVendor => this.DeviceId >= FirstTuringDevice,
        IntelVendor or AmdVendor => true,
        _ => false,
    };

    /// <summary>
    /// Whether the card is an NVIDIA card, which reaches the container through the NVIDIA Container Toolkit
    /// </summary>
    public bool Nvidia => this.VendorId == NvidiaVendor;

    #endregion
}

/// <summary>
/// The graphics card LuxDSP is given, as its container receives it
/// </summary>
/// <param name="Name">The name of the card</param>
/// <param name="CdiDevice">For an NVIDIA card, its CDI device, as <c>nvidia.com/gpu=0</c></param>
/// <param name="RenderNode">For an Intel or AMD card, its render node</param>
/// <param name="RenderGroup">For an Intel or AMD card, the group that owns its render node</param>
public sealed record GraphicsAssignment(string Name, string? CdiDevice, string? RenderNode, int? RenderGroup)
{
    #region Public methods

    /// <summary>
    /// The assignment of a card of the host
    /// </summary>
    /// <param name="card">The card</param>
    /// <param name="cards">All the cards of the host, which number the NVIDIA cards in the order of their addresses</param>
    /// <param name="renderGroup">For an Intel or AMD card, the group that owns its render node</param>
    /// <returns>The assignment</returns>
    public static GraphicsAssignment For(GraphicsCard card, IReadOnlyList<GraphicsCard> cards, int? renderGroup)
    {
        if (!card.Nvidia)
            return new GraphicsAssignment(card.Name, null, card.RenderNode, renderGroup);

        int index = cards.Where(other => other.Nvidia).OrderBy(other => other.Slot, StringComparer.Ordinal).ToList().FindIndex(other => other.Slot == card.Slot);
        return new GraphicsAssignment(card.Name, $"nvidia.com/gpu={index}", null, null);
    }

    #endregion
}
