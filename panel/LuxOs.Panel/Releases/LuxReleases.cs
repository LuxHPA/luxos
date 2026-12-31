using LuxOs.Panel.Catalog;
using LuxOs.Panel.HostSystem;

namespace LuxOs.Panel.Releases;

/// <summary>
/// The releases of Lux: the latest of each of its services, each with its own version
/// </summary>
public sealed class LuxReleases
{
    #region Constants

    /// <summary>
    /// The checksums file of a LuxPlayer release
    /// </summary>
    public const string ChecksumsAsset = "SHA256SUMS";

    #endregion

    #region Fields

    /// <summary>
    /// The releases on GitHub
    /// </summary>
    private readonly GitHubReleases _github;

    /// <summary>
    /// The repository of each service of Lux
    /// </summary>
    private readonly IReadOnlyDictionary<ServiceId, string> _repositories;

    /// <summary>
    /// The LuxPlayer archive of this system
    /// </summary>
    private readonly string _playerAsset;

    #endregion

    #region Constructor

    /// <summary>
    /// Creates the reader
    /// </summary>
    /// <param name="github">The releases on GitHub</param>
    /// <param name="catalog">The catalog, with the repositories of the services of Lux</param>
    /// <param name="platform">The machine of the appliance, with its LuxPlayer archive</param>
    public LuxReleases(GitHubReleases github, ServiceCatalog catalog, HostPlatform platform)
    {
        this._github = github;
        this._repositories = catalog.Entries
            .Where(entry => entry.ReleaseRepository is not null)
            .ToDictionary(entry => entry.Id, entry => entry.ReleaseRepository!);
        this._playerAsset = platform.LuxPlayerArchive;
    }

    #endregion

    #region Public methods

    /// <summary>
    /// The latest release of Lux
    /// </summary>
    /// <param name="cancellation">Cancels the requests</param>
    /// <returns>The release, or <see langword="null"/> when no service has one</returns>
    public async Task<LuxRelease?> LatestAsync(CancellationToken cancellation)
    {
        KeyValuePair<ServiceId, IReadOnlyList<GitHubRelease>>[] releases = await Task.WhenAll(this._repositories.Select(async pair =>
            KeyValuePair.Create(pair.Key, await this._github.ListAsync(pair.Value, cancellation))));
        return Latest(releases.ToDictionary(), this._playerAsset);
    }

    /// <summary>
    /// The latest release of each service
    /// </summary>
    /// <param name="releases">The releases of each service</param>
    /// <param name="playerAsset">The LuxPlayer archive of this system</param>
    /// <returns>The release, or <see langword="null"/> when no service has one</returns>
    internal static LuxRelease? Latest(IReadOnlyDictionary<ServiceId, IReadOnlyList<GitHubRelease>> releases, string playerAsset)
    {
        Dictionary<ServiceId, GitHubRelease> latest = releases
            .Where(pair => pair.Value.Count > 0)
            .ToDictionary(pair => pair.Key, pair => pair.Value.MaxBy(release => release.Version)!);
        GitHubRelease? player = latest.GetValueOrDefault(ServiceId.LuxPlayer);
        return latest.Count == 0
            ? null
            : new LuxRelease(
                latest.ToDictionary(pair => pair.Key, pair => pair.Value.Version),
                player?.Assets.GetValueOrDefault(playerAsset),
                player?.Assets.GetValueOrDefault(ChecksumsAsset));
    }

    #endregion
}

/// <summary>
/// A release of Lux
/// </summary>
/// <param name="Versions">The latest version of each service that has one</param>
/// <param name="PlayerArchive">The LuxPlayer archive of this system, when the release has it</param>
/// <param name="PlayerChecksums">The checksums of the LuxPlayer release, when it has them</param>
public sealed record LuxRelease(IReadOnlyDictionary<ServiceId, SemanticVersion> Versions, Uri? PlayerArchive, Uri? PlayerChecksums)
{
    /// <summary>
    /// The version of a service of the release
    /// </summary>
    /// <param name="id">A service of Lux</param>
    /// <returns>The version, when the service has one</returns>
    public SemanticVersion? VersionOf(ServiceId id) => this.Versions.TryGetValue(id, out SemanticVersion version) ? version : null;
}
