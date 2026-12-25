using LuxOs.Panel.Stats;

namespace LuxOs.Panel.Tests;

/// <summary>
/// The temperature of the processor from the hardware monitors of the host
/// </summary>
public sealed class ProcHostMetricsTests : IDisposable
{
    #region Fields

    /// <summary>
    /// The folder that stands for <c>/sys/class/hwmon</c>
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

        Assert.Equal(52, ProcHostMetrics.Temperature(this._folder));
    }

    /// <summary>
    /// An Atom has the sensors of its cores only, next to an ACPI zone at zero
    /// </summary>
    [Fact]
    public void AtomGivesItsHottestCore()
    {
        this.Monitor("acpitz", (1, 0));
        this.Monitor("coretemp", (2, 35000), (3, 37000), (4, 36000));

        Assert.Equal(37, ProcHostMetrics.Temperature(this._folder));
    }

    /// <summary>
    /// A sensor at zero gives no temperature
    /// </summary>
    [Fact]
    public void ZeroIsNoTemperature()
    {
        this.Monitor("acpitz", (1, 0));

        Assert.Null(ProcHostMetrics.Temperature(this._folder));
    }

    /// <inheritdoc />
    public void Dispose() => Directory.Delete(this._folder, true);

    #endregion

    #region Private methods

    /// <summary>
    /// Writes a hardware monitor
    /// </summary>
    /// <param name="name">Its name</param>
    /// <param name="sensors">The number of each sensor with its thousandths of a degree</param>
    private void Monitor(string name, params (int Number, int Value)[] sensors)
    {
        string monitor = Directory.CreateDirectory(Path.Combine(this._folder, name)).FullName;
        File.WriteAllText(Path.Combine(monitor, "name"), $"{name}\n");
        foreach ((int number, int value) in sensors)
            File.WriteAllText(Path.Combine(monitor, $"temp{number}_input"), $"{value}\n");
    }

    #endregion
}
