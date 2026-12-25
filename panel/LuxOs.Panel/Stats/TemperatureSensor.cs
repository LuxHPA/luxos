namespace LuxOs.Panel.Stats;

/// <summary>
/// A temperature sensor of the host
/// </summary>
/// <param name="Id">What names it across the restarts: its monitor, the device of the monitor and its number</param>
/// <param name="Name">Its monitor, with its own label when it has one, as <c>coretemp · Core 0</c></param>
/// <param name="Celsius">Its temperature</param>
public sealed record TemperatureSensor(string Id, string Name, double Celsius);
