using LuxOs.Commands;
using LuxOs.Panel.HostSystem;

namespace LuxOs.Panel.Tests;

/// <summary>
/// The files of the host read through a program
/// </summary>
public sealed class HostFileStreamTests
{
    #region Public methods

    /// <summary>
    /// Closing a file from a page ends when the program ends, also when that comes after the end of its output
    /// </summary>
    [Fact]
    public void ClosesOnThePageThatWaits()
    {
        Assert.True(FrozenPage.Run(() => new HostFileStream(Programs.Start("sh", ["-c", "exec >&-; sleep 0.3"]), false).Dispose()));
    }

    #endregion
}
