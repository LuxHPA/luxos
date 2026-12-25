using LuxOs.Panel.Alerts;
using LuxOs.Panel.Configuration;
using Microsoft.Extensions.Options;

namespace LuxOs.Panel.Tests;

/// <summary>
/// The files of the panel survive a writing cut short, and a damaged one lets the panel start
/// </summary>
public sealed class DataFileTests : IDisposable
{
    #region Fields

    /// <summary>
    /// A folder of the test, deleted at its end
    /// </summary>
    private readonly string _folder = Directory.CreateTempSubdirectory("lux-data-file-").FullName;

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
    public async Task AlertsStartWithADamagedFile(string content)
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

    /// <summary>
    /// A writing that stops halfway leaves the file before it, and a secret file is for its owner only
    /// </summary>
    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public void WritingReplacesTheWholeFile()
    {
        string file = Path.Combine(this._folder, "backup.json");
        DataFile.Write(file, new[] { "first" }, true);
        File.WriteAllText(file + ".new", "[\"sec");

        Assert.Equal(["first"], DataFile.Read<string[]>(file, []));
        DataFile.Write(file, new[] { "second" }, true);

        Assert.Equal(["second"], DataFile.Read<string[]>(file, []));
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(file));
        Assert.Equal([file], Directory.GetFiles(this._folder));
    }

    #endregion
}
