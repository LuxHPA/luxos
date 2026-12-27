using LuxOs.Commands;
using LuxOs.Panel.HostSystem;

namespace LuxOs.Panel.Tests;

/// <summary>
/// The files of the host written through a program
/// </summary>
public sealed class HostShellTests : IDisposable
{
    #region Fields

    /// <summary>
    /// The folder of the files
    /// </summary>
    private readonly string _folder = Directory.CreateTempSubdirectory("lux-host-shell-").FullName;

    #endregion

    #region Public methods

    /// <inheritdoc />
    public void Dispose() => Directory.Delete(this._folder, true);

    /// <summary>
    /// A writing puts the whole file in place with its mode, and one that stops halfway leaves the file before it
    /// </summary>
    /// <returns>A task that completes with the test</returns>
    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task WritingReplacesTheWholeFile()
    {
        string file = Path.Combine(this._folder, "credentials", "nas");

        await Write(file, "first", "0600");
        await Assert.ThrowsAsync<HostCommandException>(() => Write(file, "second", "no-mode"));
        Assert.Equal("first", await File.ReadAllTextAsync(file));
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(file));

        await Write(file, "third", "0644");
        Assert.Equal("third", await File.ReadAllTextAsync(file));
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead, File.GetUnixFileMode(file));
        Assert.Equal([file], Directory.GetFiles(Path.GetDirectoryName(file)!));
    }

    #endregion

    #region Private methods

    /// <summary>
    /// Writes a file of this computer as one of the host
    /// </summary>
    /// <param name="path">The file</param>
    /// <param name="content">The content</param>
    /// <param name="mode">The mode</param>
    /// <returns>A task that completes when the file is written</returns>
    private static Task<string> Write(string path, string content, string mode) =>
        HostShell.CompleteAsync("sh", Programs.Start("sh", HostShell.WriteArguments(path, mode)), content, CancellationToken.None);

    #endregion
}
