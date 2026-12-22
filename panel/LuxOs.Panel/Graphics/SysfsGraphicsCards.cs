using System.Diagnostics;
using LuxOs.Panel.HostSystem;

namespace LuxOs.Panel.Graphics;

/// <summary>
/// The graphics cards of the host from <c>/sys/class/drm</c>, named by <c>lspci</c> with its database of PCI ids
/// </summary>
/// <param name="shell">The programs of the host</param>
public sealed class SysfsGraphicsCards(HostShell shell) : IGraphicsCards
{
    #region Constants

    /// <summary>
    /// The devices of the graphics drivers
    /// </summary>
    private const string DrmFolder = "/sys/class/drm";

    #endregion

    #region Public methods

    /// <inheritdoc />
    public async Task<IReadOnlyList<GraphicsCard>> CardsAsync(CancellationToken cancellation)
    {
        List<GraphicsCard> cards = [];
        foreach (string node in Directory.EnumerateDirectories(DrmFolder, "renderD*"))
        {
            string device = Path.Combine(node, "device");
            string slot = Path.GetFileName(new DirectoryInfo(device).ResolveLinkTarget(true)!.FullName);
            int vendor = GraphicsCard.ParseId(await File.ReadAllTextAsync(Path.Combine(device, "vendor"), cancellation));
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
        ProcessStartInfo start = new ProcessStartInfo("lspci") { RedirectStandardOutput = true };
        foreach (string argument in (string[])["-mm", "-s", slot])
            start.ArgumentList.Add(argument);
        using Process process = Process.Start(start)!;
        string line = await process.StandardOutput.ReadToEndAsync(cancellation);
        await process.WaitForExitAsync(cancellation);
        return GraphicsCard.NameFromLspci(line);
    }

    #endregion
}
