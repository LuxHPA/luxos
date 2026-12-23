using LuxOs.Panel.Catalog;
using LuxOs.Panel.Releases;

namespace LuxOs.Panel.Tests;

/// <summary>
/// LuxDSP and LuxPlayer move each to its latest release
/// </summary>
public sealed class LuxSuiteTests
{
    #region Public methods

    [Fact]
    public async Task UpdateMovesEachToItsLatestVersion()
    {
        Component dsp = new Component(ServiceId.LuxDsp, Version(0, 3, 9));
        Component player = new Component(ServiceId.LuxPlayer, Version(0, 3, 7));

        await new LuxSuite([dsp, player]).UpdateAsync(new LuxRelease(Version(0, 4, 0), Version(0, 4, 1), null, null), CancellationToken.None);

        Assert.Equal(Version(0, 4, 0), dsp.Installed);
        Assert.Equal(Version(0, 4, 1), player.Installed);
    }

    [Fact]
    public async Task UpdateLeavesAServiceNotInstalledSo()
    {
        Component dsp = new Component(ServiceId.LuxDsp, Version(0, 3, 9));
        Component player = new Component(ServiceId.LuxPlayer, null);

        await new LuxSuite([dsp, player]).UpdateAsync(new LuxRelease(Version(0, 4, 0), Version(0, 4, 1), null, null), CancellationToken.None);

        Assert.Equal(Version(0, 4, 0), dsp.Installed);
        Assert.Null(player.Installed);
    }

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

    #region Nested types

    /// <summary>
    /// A service of Lux that installs what it is asked to
    /// </summary>
    /// <param name="id">The service</param>
    /// <param name="installed">The version installed at first</param>
    private sealed class Component(ServiceId id, SemanticVersion? installed) : ILuxComponent
    {
        /// <summary>
        /// The version installed now
        /// </summary>
        public SemanticVersion? Installed { get; private set; } = installed;

        /// <inheritdoc />
        public ServiceId Id => id;

        /// <inheritdoc />
        public Task<SemanticVersion?> InstalledVersionAsync(CancellationToken cancellation) => Task.FromResult(this.Installed);

        /// <inheritdoc />
        public Task InstallAsync(LuxRelease release, CancellationToken cancellation)
        {
            this.Installed = release.VersionOf(this.Id);
            return Task.CompletedTask;
        }
    }

    #endregion
}
