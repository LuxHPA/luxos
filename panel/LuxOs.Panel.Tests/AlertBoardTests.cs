using LuxOs.Panel.Alerts;
using LuxOs.Panel.Configuration;
using Microsoft.Extensions.Options;

namespace LuxOs.Panel.Tests;

/// <summary>
/// The alerts of the panel in their file
/// </summary>
public sealed class AlertBoardTests : IDisposable
{
    #region Fields

    /// <summary>
    /// A folder of the test, deleted at its end
    /// </summary>
    private readonly string _folder = Directory.CreateTempSubdirectory("lux-alerts-").FullName;

    #endregion

    #region Public methods

    /// <inheritdoc />
    public void Dispose()
    {
        Directory.Delete(this._folder, true);
    }

    /// <summary>
    /// The alerts start empty from a file cut short, record again and read back what they recorded
    /// </summary>
    [Theory]
    [InlineData("")]
    [InlineData("[{\"id\":\"")]
    public async Task StartsWithADamagedFile(string content)
    {
        string file = Path.Combine(this._folder, "panel", "alerts.json");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        await File.WriteAllTextAsync(file, content);
        IOptions<PanelOptions> options = Options.Create(new PanelOptions { DataRoot = this._folder });

        AlertBoard damaged = new AlertBoard([], options);
        Assert.Empty(await damaged.ReadAsync(CancellationToken.None));
        damaged.Record(AlertSeverity.Failure, AlertCode.BackupFailed, "nas", "no space");

        Alert alert = Assert.Single(await new AlertBoard([], options).ReadAsync(CancellationToken.None));
        Assert.Equal(AlertCode.BackupFailed, alert.Code);
    }

    #endregion
}
