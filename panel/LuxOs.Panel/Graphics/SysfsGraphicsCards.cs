using System.Diagnostics;
using LuxOs.Commands;
using LuxOs.Panel.Configuration;
using LuxOs.Panel.HostSystem;
using Microsoft.Extensions.Options;

namespace LuxOs.Panel.Graphics;

/// <summary>
/// The graphics cards of the host from <c>/sys/class/drm</c>, named by <c>lspci</c> with its database of PCI ids. The
/// graphics of a Raspberry Pi has no PCI id and is not a card, so LuxDSP runs on the processor there
/// </summary>
/// <param name="shell">The programs of the host</param>
/// <param name="options">The settings of the panel, with the folder of the devices</param>
public sealed class SysfsGraphicsCards(HostShell shell, IOptions<PanelOptions> options) : IGraphicsCards
{
    #region Public methods

    /// <inheritdoc />
    public async Task<IReadOnlyList<GraphicsCard>> CardsAsync(CancellationToken cancellation)
    {
        List<GraphicsCard> cards = [];
        foreach (string node in Directory.EnumerateDirectories(options.Value.GraphicsDevices, "renderD*"))
        {
            string device = Path.Combine(node, "device");
            string vendorFile = Path.Combine(device, "vendor");
            if (!File.Exists(vendorFile))
                continue;
            string slot = Path.GetFileName(new DirectoryInfo(device).ResolveLinkTarget(true)!.FullName);
            int vendor = GraphicsCard.ParseId(await File.ReadAllTextAsync(vendorFile, cancellation));
            int model = GraphicsCard.ParseId(await File.ReadAllTextAsync(Path.Combine(device, "device"), cancellation));
            string memory = Path.Combine(device, "mem_info_vram_total");
            long? video = File.Exists(memory) ? long.Parse(await File.ReadAllTextAsync(memory, cancellation)) : null;
            string name = await NameAsync(slot, cancellation) ?? $"{vendor:x4}:{model:x4}";
            cards.Add(new GraphicsCard(slot, vendor, model, name, $"/dev/dri/{Path.GetFileName(node)}", video));
        }
        return cards.OrderBy(card => card.Slot, StringComparer.Ordinal).ToList();
    }

    /// <inheritdoc />
    public async Task<int> RenderGroupAsync(GraphicsCard card, CancellationToken cancellation) =>
        int.Parse(await shell.RunAsync("stat", ["-c", "%g", card.RenderNode], null, cancellation));

    #endregion

    #region Private methods

    /// <summary>
    /// The name of a card from lspci, which reads the PCI devices of the sysfs the panel shares with the host
    /// </summary>
    /// <param name="slot">The PCI address of the card</param>
    /// <param name="cancellation">Cancels the reading</param>
    /// <returns>The name, or <see langword="null"/> when lspci does not know the model</returns>
    private static async Task<string?> NameAsync(string slot, CancellationToken cancellation)
    {
        using Process process = Programs.Start("lspci", ["-mm", "-s", slot]);
        return GraphicsCard.NameFromLspci((await Programs.CompleteAsync(process, null, cancellation)).Output);
    }

    #endregion
}
