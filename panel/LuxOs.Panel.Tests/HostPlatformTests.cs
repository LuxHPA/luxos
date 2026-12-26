using System.Runtime.InteropServices;
using LuxOs.Panel.HostSystem;

namespace LuxOs.Panel.Tests;

/// <summary>
/// The facts of the machine from the files of its system
/// </summary>
public sealed class HostPlatformTests : IDisposable
{
    #region Fields

    /// <summary>
    /// The files of the host
    /// </summary>
    private readonly string _root = Directory.CreateTempSubdirectory("lux-platform-").FullName;

    #endregion

    #region Public methods

    /// <inheritdoc />
    public void Dispose()
    {
        Directory.Delete(this._root, true);
    }

    /// <summary>
    /// A PC has ZFS, and its own bundles and LuxPlayer
    /// </summary>
    [Fact]
    public void Pc()
    {
        this.Write("etc/os-release", "NAME=\"Lux OS\"\nID=luxos\nIMAGE_ID=luxos\nIMAGE_VERSION=0.9.0\n");
        this.Write("usr/sbin/zpool", string.Empty);

        HostPlatform platform = HostPlatform.Read(this._root, Architecture.X64);

        Assert.Equal(new HostPlatform("luxos", Architecture.X64, true, false), platform);
        Assert.Equal("luxplayer-linux-x64.tar.gz", platform.LuxPlayerArchive);
    }

    /// <summary>
    /// A Raspberry Pi sets the sound card of its board, and has its own bundles and LuxPlayer
    /// </summary>
    [Fact]
    public void RaspberryPi()
    {
        this.Write("etc/os-release", "NAME=\"Lux OS\"\nID=luxos\nIMAGE_ID=\"luxos-rpi\"\nIMAGE_VERSION=0.9.0\n");
        this.Write("usr/lib/lux/lux-sound-card", string.Empty);

        HostPlatform platform = HostPlatform.Read(this._root, Architecture.Arm64);

        Assert.Equal(new HostPlatform("luxos-rpi", Architecture.Arm64, false, true), platform);
        Assert.Equal("luxplayer-linux-arm64.tar.gz", platform.LuxPlayerArchive);
    }

    #endregion

    #region Private methods

    /// <summary>
    /// Writes a file of the host
    /// </summary>
    /// <param name="path">Its path from the root</param>
    /// <param name="content">The content</param>
    private void Write(string path, string content)
    {
        string file = Path.Combine(this._root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, content);
    }

    #endregion
}
