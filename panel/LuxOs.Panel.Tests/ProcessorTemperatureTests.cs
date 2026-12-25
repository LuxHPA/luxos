using LuxOs.Panel.Configuration;
using LuxOs.Panel.Setup;
using LuxOs.Panel.Stats;
using Microsoft.Extensions.Options;

namespace LuxOs.Panel.Tests;

/// <summary>
/// The temperature of the processor from the hardware monitors of the host
/// </summary>
public sealed class ProcessorTemperatureTests : IDisposable
{
    #region Fields

    /// <summary>
    /// The folder of the data root and, under it, of the hardware monitors
    /// </summary>
    private readonly string _folder = Directory.CreateTempSubdirectory("hwmon").FullName;

    #endregion

    #region Public methods

    /// <summary>
    /// The package comes before the cores
    /// </summary>
    [Fact]
    public void PackageComesFirst()
    {
        this.Monitor("coretemp", (1, 52000), (2, 55000));

        Assert.Equal(52, this.Temperature().Read());
    }

    /// <summary>
    /// An Atom has the sensors of its cores only, next to an ACPI zone at zero
    /// </summary>
    [Fact]
    public void AtomGivesItsHottestCore()
    {
        this.Monitor("acpitz", (1, 0));
        this.Monitor("coretemp", (2, 35000), (3, 37000), (4, 36000));

        Assert.Equal(37, this.Temperature().Read());
    }

    /// <summary>
    /// A sensor at zero gives no temperature
    /// </summary>
    [Fact]
    public void ZeroIsNoTemperature()
    {
        this.Monitor("acpitz", (1, 0));

        Assert.Null(this.Temperature().Read());
    }

    /// <summary>
    /// The sensor chosen counts after a restart of the panel, whatever the number of its monitor; the automatic one comes
    /// back when the host does not have it
    /// </summary>
    /// <returns>A task that completes with the test</returns>
    [Fact]
    public async Task ChosenSensorComesFirst()
    {
        this.Monitor("coretemp", (1, 52000));
        this.Monitor("soc_dts0", (1, 34000));
        TemperatureSensor sensor = this.Temperature().Sensors().Single(sensor => sensor.Name == "soc_dts0");

        await this.Temperature().ChooseAsync(sensor.Id);
        Assert.Equal(34, this.Temperature().Read());
        Assert.Equal(52, this.Temperature().ReadAutomatic());

        Directory.Move(Path.Combine(this.Monitors, "soc_dts0"), Path.Combine(this.Monitors, "hwmon9"));
        Assert.Equal(34, this.Temperature().Read());

        Directory.Delete(Path.Combine(this.Monitors, "hwmon9"), true);
        Assert.Equal(52, this.Temperature().Read());
    }

    /// <inheritdoc />
    public void Dispose() => Directory.Delete(this._folder, true);

    #endregion

    #region Private methods

    /// <summary>
    /// The temperature as a panel just started reads it
    /// </summary>
    /// <returns>The temperature of the processor</returns>
    private ProcessorTemperature Temperature()
    {
        IOptions<PanelOptions> options = Options.Create(new PanelOptions { DataRoot = this._folder, HardwareMonitors = this.Monitors });
        return new ProcessorTemperature(options, new ApplianceStore(options));
    }

    /// <summary>
    /// Writes a hardware monitor
    /// </summary>
    /// <param name="name">Its name</param>
    /// <param name="sensors">The number of each sensor with its thousandths of a degree</param>
    private void Monitor(string name, params (int Number, int Value)[] sensors)
    {
        string monitor = Directory.CreateDirectory(Path.Combine(this.Monitors, name)).FullName;
        File.WriteAllText(Path.Combine(monitor, "name"), $"{name}\n");
        foreach ((int number, int value) in sensors)
            File.WriteAllText(Path.Combine(monitor, $"temp{number}_input"), $"{value}\n");
    }

    #endregion

    #region Properties

    /// <summary>
    /// The folder that stands for <c>/sys/class/hwmon</c>
    /// </summary>
    private string Monitors => Path.Combine(this._folder, "hwmon");

    #endregion
}
