using System.Text.Json;

namespace LuxOs.Panel.Storage;

/// <summary>
/// The health of a disk as its SMART data tell it
/// </summary>
/// <param name="Passed">Whether the overall assessment of the disk passed, none when the disk did not answer</param>
/// <param name="Solid">Whether it is a solid-state disk</param>
/// <param name="TemperatureCelsius">Its temperature now</param>
/// <param name="TemperatureLimit">The highest temperature it works at: its own limit, or the usual one of its kind</param>
/// <param name="ReallocatedSectors">The sectors it moved away from damaged spots, for a disk that counts them</param>
/// <param name="WearPercent">The share of its endurance used, for a solid-state disk that tells it</param>
/// <param name="PowerOnHours">The hours it worked</param>
/// <param name="LastTest">The outcome of its most recent self-test, none when it never ran one</param>
/// <param name="Asleep">Whether it was in standby and was not woken to be read</param>
public sealed record DiskHealth(
    bool? Passed,
    bool Solid,
    int? TemperatureCelsius,
    int TemperatureLimit,
    long? ReallocatedSectors,
    int? WearPercent,
    long? PowerOnHours,
    SelfTest? LastTest,
    bool Asleep)
{
    #region Properties

    /// <summary>
    /// Whether the disk is hotter than it works at
    /// </summary>
    public bool Hot => this.TemperatureCelsius > this.TemperatureLimit;

    /// <summary>
    /// Whether the disk reports a problem: a failed assessment or a failed self-test
    /// </summary>
    public bool Failing => this.Passed == false || this.LastTest is { Passed: false };

    #endregion
}

/// <summary>
/// The outcome of a self-test of a disk
/// </summary>
/// <param name="Kind">The test, as the disk names it: <c>Short offline</c>, <c>Extended offline</c>, <c>Short</c>...</param>
/// <param name="Passed">Whether it completed without error</param>
/// <param name="Result">What the disk said of it</param>
/// <param name="PowerOnHours">The age of the disk when it ran</param>
public sealed record SelfTest(string Kind, bool Passed, string Result, long? PowerOnHours);

/// <summary>
/// The SMART data of a disk as <c>smartctl -j -a</c> writes them, for SATA and NVMe disks alike
/// </summary>
public static class SmartReport
{
    #region Constants

    /// <summary>
    /// The usual highest working temperature of a hard disk, when the disk does not tell its own
    /// </summary>
    public const int HardDiskLimit = 60;

    /// <summary>
    /// The usual highest working temperature of a solid-state disk, when the disk does not tell its own
    /// </summary>
    public const int SolidStateLimit = 70;

    #endregion

    #region Static fields

    /// <summary>
    /// The attributes that tell the endurance left of a SATA solid-state disk in their normalized value, the most
    /// precise first: SSD life left, media wearout indicator, wear leveling count, percent lifetime remaining
    /// </summary>
    private static readonly int[] s_lifeAttributes = [231, 233, 177, 202];

    #endregion

    #region Public methods

    /// <summary>
    /// The health of a disk from the output of <c>smartctl -j -a -n standby</c>
    /// </summary>
    /// <param name="json">The output</param>
    /// <returns>The health</returns>
    public static DiskHealth Parse(string json)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        JsonElement root = document.RootElement;
        bool nvme = root.TryGetProperty("nvme_smart_health_information_log", out JsonElement nvmeLog);
        // smartctl ends with bit 1 when the disk sleeps and -n standby keeps it asleep
        bool asleep = Path(root, "smartctl", "exit_status") is { ValueKind: JsonValueKind.Number } status && (status.GetInt32() & 2) != 0
                      && !root.TryGetProperty("smart_status", out _);
        bool solid = nvme || Path(root, "rotation_rate") is { ValueKind: JsonValueKind.Number } rate && rate.GetInt32() == 0;

        // smartctl reports 0 for a disk without a temperature sensor
        int? temperature = Path(root, "temperature", "current")?.GetInt32() is int current and > 0 ? current : null;
        int? limit = Path(root, "temperature", "op_limit_max")?.GetInt32()
                     ?? Path(root, "nvme_composite_temperature_threshold", "warning")?.GetInt32();

        long? reallocated = null;
        int? wear = null;
        if (nvme)
            wear = nvmeLog.TryGetProperty("percentage_used", out JsonElement used) ? used.GetInt32() : null;
        else
        {
            Dictionary<int, JsonElement> attributes = Path(root, "ata_smart_attributes", "table") is JsonElement table
                ? table.EnumerateArray().ToDictionary(attribute => attribute.GetProperty("id").GetInt32())
                : [];
            if (attributes.TryGetValue(5, out JsonElement sectors))
                reallocated = sectors.GetProperty("raw").GetProperty("value").GetInt64();
            if (solid)
                wear = EnduranceIndicator(root) ?? s_lifeAttributes.Where(attributes.ContainsKey).Select(id => 100 - attributes[id].GetProperty("value").GetInt32()).Cast<int?>().FirstOrDefault();
        }

        return new DiskHealth(
            Path(root, "smart_status", "passed")?.GetBoolean(),
            solid,
            temperature,
            limit ?? (solid ? SolidStateLimit : HardDiskLimit),
            reallocated,
            wear is int percent ? Math.Clamp(percent, 0, 255) : null,
            Path(root, "power_on_time", "hours")?.GetInt64(),
            nvme ? NvmeTest(root) : AtaTest(root),
            asleep);
    }

    #endregion

    #region Private methods

    /// <summary>
    /// The percentage used endurance indicator of the device statistics of a SATA disk
    /// </summary>
    /// <param name="root">The report</param>
    /// <returns>The percentage, none when the disk does not keep it</returns>
    private static int? EnduranceIndicator(JsonElement root) =>
        Path(root, "ata_device_statistics", "pages") is JsonElement pages
            ? pages.EnumerateArray()
                .Where(page => page.TryGetProperty("table", out _))
                .SelectMany(page => page.GetProperty("table").EnumerateArray())
                .Where(entry => entry.TryGetProperty("name", out JsonElement name) && name.GetString() == "Percentage Used Endurance Indicator" && entry.TryGetProperty("value", out _))
                .Select(entry => (int?)entry.GetProperty("value").GetInt32())
                .FirstOrDefault()
            : null;

    /// <summary>
    /// The most recent self-test of a SATA disk
    /// </summary>
    /// <param name="root">The report</param>
    /// <returns>The test</returns>
    private static SelfTest? AtaTest(JsonElement root) =>
        Path(root, "ata_smart_self_test_log", "standard", "table") is JsonElement table && table.GetArrayLength() > 0
            ? new SelfTest(
                table[0].GetProperty("type").GetProperty("string").GetString()!,
                Path(table[0], "status", "passed")?.GetBoolean() ?? true,
                table[0].GetProperty("status").GetProperty("string").GetString()!,
                Path(table[0], "lifetime_hours")?.GetInt64())
            : null;

    /// <summary>
    /// The most recent self-test of an NVMe disk
    /// </summary>
    /// <param name="root">The report</param>
    /// <returns>The test</returns>
    private static SelfTest? NvmeTest(JsonElement root) =>
        Path(root, "nvme_self_test_log", "table") is JsonElement table && table.GetArrayLength() > 0
            ? new SelfTest(
                table[0].GetProperty("self_test_code").GetProperty("string").GetString()!,
                table[0].GetProperty("self_test_result").GetProperty("value").GetInt32() == 0,
                table[0].GetProperty("self_test_result").GetProperty("string").GetString()!,
                Path(table[0], "power_on_hours")?.GetInt64())
            : null;

    /// <summary>
    /// A value at a path of fields
    /// </summary>
    /// <param name="element">Where the path starts</param>
    /// <param name="names">The fields</param>
    /// <returns>The value, none when a field is missing</returns>
    private static JsonElement? Path(JsonElement element, params string[] names)
    {
        foreach (string name in names)
        {
            if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out element))
                return null;
        }
        return element;
    }

    #endregion
}
