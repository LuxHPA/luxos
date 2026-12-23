using System.Text.Json;

namespace LuxOs.Panel.SystemImage;

/// <summary>
/// The two system slots as the user sees them: the one the system runs from, whether the system confirmed it, the other
/// one with whether it boots, and whether the next boot moves to the other one; with the compatible string of the
/// system, which a bundle must declare to be installed
/// </summary>
/// <param name="Compatible">The compatible string of the system, as <c>luxos-x86-64</c></param>
/// <param name="Booted">The boot name of the slot the system runs from, as <c>A</c></param>
/// <param name="BootedHealth">Whether the slot the system runs from is confirmed: a slot on trial after an update is
/// not good until the system confirms it</param>
/// <param name="Other">The boot name of the other slot, or <see langword="null"/> when the system has one slot</param>
/// <param name="OtherHealth">Whether the other slot boots</param>
/// <param name="RestartPending">The next boot starts the other slot, which holds a newly installed system</param>
public sealed record SlotOverview(string Compatible, string Booted, SlotHealth BootedHealth, string? Other, SlotHealth OtherHealth, bool RestartPending)
{
    #region Public methods

    /// <summary>
    /// Reads the output of <c>rauc status --output-format=json</c>: <c>compatible</c> is the compatible string of the
    /// system, <c>booted</c> is the boot name of the slot the system
    /// runs from, <c>boot_primary</c> the name of the slot the next boot starts, <c>slots</c> one object per slot, keyed
    /// by its name, with its <c>bootname</c> and its <c>boot_status</c>
    /// </summary>
    /// <param name="json">The output</param>
    /// <returns>The slots</returns>
    /// <exception cref="JsonException">The output is not the status of RAUC</exception>
    public static SlotOverview Parse(string json)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        JsonElement root = document.RootElement;
        string compatible = root.GetProperty("compatible").GetString() ?? throw new JsonException("RAUC names no compatible string");
        string booted = root.GetProperty("booted").GetString() ?? throw new JsonException("RAUC names no booted slot");
        string? primary = root.TryGetProperty("boot_primary", out JsonElement primaryElement) ? primaryElement.GetString() : null;

        string? other = null;
        SlotHealth bootedHealth = SlotHealth.Unknown;
        SlotHealth health = SlotHealth.Unknown;
        string? primaryBootName = null;
        foreach (JsonProperty slot in root.GetProperty("slots").EnumerateArray().SelectMany(entry => entry.EnumerateObject()))
        {
            string? bootName = slot.Value.TryGetProperty("bootname", out JsonElement bootNameElement) ? bootNameElement.GetString() : null;
            if (bootName is null)
                continue;

            if (slot.Name == primary)
                primaryBootName = bootName;
            SlotHealth slotHealth = (slot.Value.TryGetProperty("boot_status", out JsonElement status) ? status.GetString() : null) switch
            {
                "good" => SlotHealth.Good,
                "bad" => SlotHealth.Bad,
                _ => SlotHealth.Unknown,
            };
            if (bootName == booted)
            {
                bootedHealth = slotHealth;
                continue;
            }

            other = bootName;
            health = slotHealth;
        }
        return new SlotOverview(compatible, booted, bootedHealth, other, health, primaryBootName is not null && primaryBootName != booted);
    }

    #endregion
}

/// <summary>
/// Whether a slot boots, as the boot loader records it
/// </summary>
public enum SlotHealth
{
    /// <summary>
    /// The boot loader has no record of the slot
    /// </summary>
    Unknown,

    /// <summary>
    /// The slot boots
    /// </summary>
    Good,

    /// <summary>
    /// The slot does not boot, as a slot whose system failed its check or that an installation left incomplete
    /// </summary>
    Bad,
}
