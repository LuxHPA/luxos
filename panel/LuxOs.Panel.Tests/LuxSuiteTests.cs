using System.Net;
using LuxOs.Panel.Catalog;
using LuxOs.Panel.Releases;

namespace LuxOs.Panel.Tests;

/// <summary>
/// The latest release of the services of Lux, each its own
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

        LuxRelease? latest = LuxReleases.Latest(new Dictionary<ServiceId, IReadOnlyList<GitHubRelease>>
        {
            [ServiceId.LuxDsp] = dsp,
            [ServiceId.LuxPlayer] = player,
            [ServiceId.LuxController] = [],
        }, "luxplayer-linux-x64.tar.gz");

        Assert.Equal(Version(0, 4, 0), latest?.VersionOf(ServiceId.LuxDsp));
        Assert.Equal(Version(0, 4, 1), latest?.VersionOf(ServiceId.LuxPlayer));
        Assert.Null(latest?.VersionOf(ServiceId.LuxController));
        Assert.Equal(archive, latest?.PlayerArchive);
    }

    /// <summary>
    /// A repository that is not public has no release, and one out of reach is an error
    /// </summary>
    /// <returns>A task that completes with the test</returns>
    [Fact]
    public async Task PrivateRepositoryHasNoRelease()
    {
        Assert.Empty(await Releases(HttpStatusCode.NotFound).ListAsync("luxcontroller", CancellationToken.None));
        await Assert.ThrowsAsync<HttpRequestException>(() => Releases(HttpStatusCode.Forbidden).ListAsync("luxcontroller", CancellationToken.None));
    }

    #endregion

    #region Private methods

    /// <summary>
    /// The releases on a GitHub that gives one answer
    /// </summary>
    /// <param name="status">The answer</param>
    /// <returns>The releases</returns>
    private static GitHubReleases Releases(HttpStatusCode status) =>
        new GitHubReleases(new HttpClient(new Answer(status)) { BaseAddress = new Uri("https://example.org/") });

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
    /// A server that gives every request the same answer
    /// </summary>
    /// <param name="status">The answer</param>
    private sealed class Answer(HttpStatusCode status) : HttpMessageHandler
    {
        /// <inheritdoc />
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(status));
    }

    #endregion
}
