using LuxOs.Panel.Catalog;
using LuxOs.Panel.Releases;

namespace LuxOs.Panel.Tests;

/// <summary>
/// The latest release of LuxDSP and LuxPlayer, each its own
/// </summary>
public sealed class LuxSuiteTests
{
    #region Public methods

    [Fact]
    public void LatestIsTheHighestOfEach()
    {
        Uri archive = new Uri("https://example.org/luxplayer-linux-x64.tar.gz");
        GitHubRelease[] dsp = [Release(0, 4, 0), Release(0, 3, 10)];
        GitHubRelease[] player = [Release(0, 4, 1, ("luxplayer-linux-x64.tar.gz", archive)), Release(0, 4, 0)];

        LuxRelease? latest = LuxReleases.Latest(dsp, player, "luxplayer-linux-x64.tar.gz");

        Assert.Equal(Version(0, 4, 0), latest?.DspVersion);
        Assert.Equal(Version(0, 4, 1), latest?.PlayerVersion);
        Assert.Equal(archive, latest?.PlayerArchive);
    }

    #endregion

    #region Private methods

    /// <summary>
    /// A version
    /// </summary>
    private static SemanticVersion Version(int major, int minor, int patch) => new SemanticVersion(major, minor, patch);

    /// <summary>
    /// A release with its files
    /// </summary>
    private static GitHubRelease Release(int major, int minor, int patch, params (string Name, Uri Address)[] assets) =>
        new GitHubRelease(Version(major, minor, patch), assets.ToDictionary(asset => asset.Name, asset => asset.Address));

    #endregion
}
