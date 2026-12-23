using System.Globalization;

namespace LuxOs.Panel.Stats;

/// <summary>
/// The readings of a Linux host from <c>/proc</c> and <c>/sys</c>, which the panel sees as the host does: the processors
/// from <c>/proc/stat</c>, the memory from <c>/proc/meminfo</c>, the temperature from the hardware monitor of the processor
/// </summary>
public sealed class ProcHostMetrics : IHostMetrics
{
    #region Static fields

    /// <summary>
    /// The hardware monitors of the processor, the most precise first: Intel, AMD, then the ACPI zone
    /// </summary>
    private static readonly string[] s_monitors = ["coretemp", "k10temp", "zenpower", "cpu_thermal", "acpitz"];

    #endregion

    #region Fields

    /// <summary>
    /// The space of the disk of the data
    /// </summary>
    private readonly DiskSpaces _disks;

    /// <summary>
    /// The time of the processors at the previous reading: all, and idle
    /// </summary>
    private (ulong Total, ulong Idle)? _previous;

    #endregion

    #region Constructor

    /// <summary>
    /// Creates the reader
    /// </summary>
    /// <param name="disks">The space of the disk of the data</param>
    public ProcHostMetrics(DiskSpaces disks)
    {
        this._disks = disks;
    }

    #endregion

    #region Public methods

    /// <inheritdoc />
    public HostReading Read() => new HostReading(this.ReadCpu(), ReadTemperature(), ReadMemory(), this._disks.Read());

    #endregion

    #region Private methods

    /// <summary>
    /// The use of the processors since the previous reading, from the <c>cpu</c> line of <c>/proc/stat</c>
    /// </summary>
    /// <returns>The use, or <see langword="null"/> on the first reading</returns>
    private double? ReadCpu()
    {
        string line = File.ReadLines("/proc/stat").First(line => line.StartsWith("cpu ", StringComparison.Ordinal));
        ulong[] fields = line.Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(1).Take(8)
            .Select(field => ulong.Parse(field, CultureInfo.InvariantCulture)).ToArray();
        // user nice system idle iowait irq softirq steal: idle and iowait are time the processors waited
        (ulong Total, ulong Idle) now = (fields.Aggregate(0UL, (sum, field) => sum + field), fields[3] + fields[4]);
        (ulong Total, ulong Idle)? previous = this._previous;
        this._previous = now;
        if (previous is null || now.Total <= previous.Value.Total)
            return null;

        double total = now.Total - previous.Value.Total;
        return 100 * (total - (now.Idle - previous.Value.Idle)) / total;
    }

    /// <summary>
    /// The memory in use, from <c>MemTotal</c> and <c>MemAvailable</c> of <c>/proc/meminfo</c>
    /// </summary>
    /// <returns>The memory</returns>
    private static MemoryReading ReadMemory()
    {
        Dictionary<string, long> fields = File.ReadLines("/proc/meminfo")
            .Select(line => line.Split(':', 2))
            .ToDictionary(
                pair => pair[0],
                pair => long.Parse(pair[1].Trim().Split(' ')[0], CultureInfo.InvariantCulture) * 1024);
        return new MemoryReading(fields["MemTotal"] - fields["MemAvailable"], fields["MemTotal"]);
    }

    /// <summary>
    /// The temperature of the processor: the first sensor of its hardware monitor, the package on Intel and Tctl on AMD
    /// </summary>
    /// <returns>The temperature, or <see langword="null"/> when the host has no such monitor</returns>
    private static double? ReadTemperature()
    {
        Dictionary<string, string> monitors = Directory.Exists("/sys/class/hwmon")
            ? Directory.EnumerateDirectories("/sys/class/hwmon")
                .Where(monitor => File.Exists(Path.Combine(monitor, "name")) && File.Exists(Path.Combine(monitor, "temp1_input")))
                .GroupBy(monitor => File.ReadAllText(Path.Combine(monitor, "name")).Trim())
                .ToDictionary(group => group.Key, group => group.First())
            : [];
        string? chosen = s_monitors.Where(monitors.ContainsKey).Select(name => monitors[name]).FirstOrDefault();
        return chosen is null
            ? null
            : long.Parse(File.ReadAllText(Path.Combine(chosen, "temp1_input")).Trim(), CultureInfo.InvariantCulture) / 1000.0;
    }

    #endregion
}
