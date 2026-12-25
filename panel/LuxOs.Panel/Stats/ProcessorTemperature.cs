using System.Globalization;
using LuxOs.Panel.Configuration;
using LuxOs.Panel.Setup;
using Microsoft.Extensions.Options;

namespace LuxOs.Panel.Stats;

/// <summary>
/// The temperature of the processor, from the hardware monitors of the host: the sensor chosen in the settings, or the one
/// that measures it best
/// </summary>
/// <param name="options">The settings of the panel, with the folder of the monitors</param>
/// <param name="appliance">The configuration of the appliance, with the sensor chosen</param>
public sealed class ProcessorTemperature(IOptions<PanelOptions> options, ApplianceStore appliance)
{
    #region Static fields

    /// <summary>
    /// The hardware monitors of the processor, the most precise first: Intel, AMD, ARM, then the ACPI zone
    /// </summary>
    private static readonly string[] s_monitors = ["coretemp", "k10temp", "zenpower", "cpu_thermal", "acpitz"];

    #endregion

    #region Public methods

    /// <summary>
    /// The temperature of the processor
    /// </summary>
    /// <returns>The temperature of the sensor chosen, the automatic one when none is chosen or the host does not have it</returns>
    public double? Read()
    {
        IReadOnlyList<Reading> readings = this.Readings();
        return readings.FirstOrDefault(reading => reading.Sensor.Id == this.Chosen)?.Sensor.Celsius ?? Automatic(readings);
    }

    /// <summary>
    /// The temperature without a sensor chosen
    /// </summary>
    /// <returns>The temperature, or <see langword="null"/> when no monitor of the processor measures it</returns>
    public double? ReadAutomatic() => Automatic(this.Readings());

    /// <summary>
    /// The sensors of the host that measure a temperature now
    /// </summary>
    /// <returns>The sensors, by name</returns>
    public IReadOnlyList<TemperatureSensor> Sensors() =>
        this.Readings().Select(reading => reading.Sensor).OrderBy(sensor => sensor.Name, StringComparer.Ordinal).ToList();

    /// <summary>
    /// Chooses the sensor of the processor
    /// </summary>
    /// <param name="sensor">The id of the sensor, or <see langword="null"/> for the automatic choice</param>
    /// <returns>A task that completes when the choice is kept</returns>
    public Task ChooseAsync(string? sensor) => appliance.UpdateAsync(settings => settings with { TemperatureSensor = sensor });

    #endregion

    #region Private methods

    /// <summary>
    /// The temperature from the most precise monitor of the processor: its first sensor, the package on Intel and Tctl on
    /// AMD, or the hottest core of a processor without it, as an Atom
    /// </summary>
    /// <param name="readings">The readings of the host</param>
    /// <returns>The temperature, or <see langword="null"/> when no monitor of the processor measures it</returns>
    private static double? Automatic(IReadOnlyList<Reading> readings)
    {
        List<Reading>? monitor = s_monitors
            .Select(name => readings.Where(reading => reading.Monitor == name).ToList())
            .FirstOrDefault(found => found.Count > 0);
        return monitor is null
            ? null
            : (monitor.FirstOrDefault(reading => reading.Number == 1) ?? monitor.MaxBy(reading => reading.Sensor.Celsius)!).Sensor.Celsius;
    }

    /// <summary>
    /// Reads every sensor of the hardware monitors. A sensor at zero or below, or one that refuses the reading, measures
    /// nothing
    /// </summary>
    /// <returns>The readings</returns>
    private List<Reading> Readings()
    {
        string folder = options.Value.HardwareMonitors;
        List<Reading> readings = [];
        foreach (string monitor in Directory.Exists(folder) ? Directory.EnumerateDirectories(folder) : [])
        {
            if (Text(Path.Combine(monitor, "name")) is not string name)
                continue;
            // The folder has a new number at every start, the device it belongs to keeps its name
            string? device = Path.GetFileName(new DirectoryInfo(Path.Combine(monitor, "device")).LinkTarget);
            foreach (string input in Directory.EnumerateFiles(monitor, "temp*_input"))
            {
                string sensor = Path.GetFileName(input)[..^"_input".Length];
                if (!long.TryParse(Text(input), CultureInfo.InvariantCulture, out long thousandths) || thousandths <= 0
                    || !int.TryParse(sensor["temp".Length..], CultureInfo.InvariantCulture, out int number))
                    continue;
                string? label = Text(Path.Combine(monitor, $"{sensor}_label"));
                readings.Add(new Reading(name, number, new TemperatureSensor($"{name}/{device}/{number}", label is null ? name : $"{name} · {label}", thousandths / 1000.0)));
            }
        }
        return readings;
    }

    /// <summary>
    /// The text of a file of a monitor
    /// </summary>
    /// <param name="file">The file</param>
    /// <returns>The text, or <see langword="null"/> when the monitor does not have or does not give it</returns>
    private static string? Text(string file)
    {
        try
        {
            return File.Exists(file) ? File.ReadAllText(file).Trim() : null;
        }
        catch (IOException)
        {
            return null;
        }
    }

    #endregion

    #region Properties

    /// <summary>
    /// The id of the sensor chosen, or <see langword="null"/> for the automatic choice
    /// </summary>
    public string? Chosen => appliance.Current.TemperatureSensor;

    #endregion

    #region Types

    /// <summary>
    /// A sensor with its place among the monitors
    /// </summary>
    /// <param name="Monitor">The name of its monitor</param>
    /// <param name="Number">Its number in the monitor, from 1</param>
    /// <param name="Sensor">The sensor</param>
    private sealed record Reading(string Monitor, int Number, TemperatureSensor Sensor);

    #endregion
}
