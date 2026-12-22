using LuxOs.Panel.Configuration;
using Microsoft.Extensions.Options;

namespace LuxOs.Panel.Releases;

/// <summary>
/// The versions of Lux: LuxDSP and LuxPlayer move together, so a version of Lux is one released by both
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
    /// The LuxPlayer archive of this system
    /// </summary>
    private readonly string _playerAsset;

    #endregion

    #region Constructor

    /// <summary>
    /// Creates the reader
    /// </summary>
    /// <param name="github">The releases on GitHub</param>
    /// <param name="options">The settings of the panel</param>
    public LuxReleases(GitHubReleases github, IOptions<PanelOptions> options)
    {
        this._github = github;
        this._playerAsset = options.Value.LuxPlayerAsset;
    }

    #endregion

    #region Public methods

    /// <summary>
    /// The most recent version of Lux
    /// </summary>
    /// <param name="cancellation">Cancels the requests</param>
    /// <returns>The release, or <see langword="null"/> when LuxDSP and LuxPlayer share no version</returns>
    public async Task<LuxRelease?> LatestAsync(CancellationToken cancellation)
    {
        (IReadOnlyList<GitHubRelease> dsp, IReadOnlyList<GitHubRelease> player) = await this.ListAsync(cancellation);
        return Latest(dsp, player, this._playerAsset);
    }

    /// <summary>
    /// A version of Lux by its number
    /// </summary>
    /// <param name="version">The version</param>
    /// <param name="cancellation">Cancels the requests</param>
    /// <returns>The release</returns>
    /// <exception cref="InvalidOperationException">LuxDSP and LuxPlayer did not both release the version</exception>
    public async Task<LuxRelease> FindAsync(SemanticVersion version, CancellationToken cancellation)
    {
        (IReadOnlyList<GitHubRelease> dsp, IReadOnlyList<GitHubRelease> player) = await this.ListAsync(cancellation);
        return Latest(
                dsp.Where(release => release.Version == version).ToList(),
                player.Where(release => release.Version == version).ToList(),
                this._playerAsset)
            ?? throw new InvalidOperationException($"Lux {version} is not released");
    }

    /// <summary>
    /// The most recent version released by both LuxDSP and LuxPlayer
    /// </summary>
    /// <param name="dsp">The releases of LuxDSP</param>
    /// <param name="player">The releases of LuxPlayer</param>
    /// <param name="playerAsset">The LuxPlayer archive of this system</param>
    /// <returns>The release, or <see langword="null"/> when they share no version</returns>
    internal static LuxRelease? Latest(IReadOnlyList<GitHubRelease> dsp, IReadOnlyList<GitHubRelease> player, string playerAsset)
    {
        HashSet<SemanticVersion> dspVersions = dsp.Select(release => release.Version).ToHashSet();
        GitHubRelease? shared = player.Where(release => dspVersions.Contains(release.Version)).MaxBy(release => release.Version);
        return shared is null
            ? null
            : new LuxRelease(shared.Version, shared.Assets.GetValueOrDefault(playerAsset), shared.Assets.GetValueOrDefault(ChecksumsAsset));
    }

    #endregion

    #region Private methods

    /// <summary>
    /// The releases of LuxDSP and of LuxPlayer
    /// </summary>
    /// <param name="cancellation">Cancels the requests</param>
    /// <returns>The releases of each</returns>
    private async Task<(IReadOnlyList<GitHubRelease> Dsp, IReadOnlyList<GitHubRelease> Player)> ListAsync(CancellationToken cancellation)
    {
        Task<IReadOnlyList<GitHubRelease>> dsp = this._github.ListAsync("luxdsp", cancellation);
        Task<IReadOnlyList<GitHubRelease>> player = this._github.ListAsync("luxplayer", cancellation);
        return (await dsp, await player);
    }

    #endregion
}

/// <summary>
/// A version of Lux
/// </summary>
/// <param name="Version">The version of LuxDSP and LuxPlayer</param>
/// <param name="PlayerArchive">The LuxPlayer archive of this system, when the release has it</param>
/// <param name="PlayerChecksums">The checksums of the LuxPlayer release, when it has them</param>
public sealed record LuxRelease(SemanticVersion Version, Uri? PlayerArchive, Uri? PlayerChecksums);
