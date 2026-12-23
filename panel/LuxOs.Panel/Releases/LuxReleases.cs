using LuxOs.Panel.Catalog;
using LuxOs.Panel.Configuration;
using Microsoft.Extensions.Options;

namespace LuxOs.Panel.Releases;

/// <summary>
/// The releases of Lux: the latest of LuxDSP and the latest of LuxPlayer, each with its own version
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
    /// The latest release of Lux
    /// </summary>
    /// <param name="cancellation">Cancels the requests</param>
    /// <returns>The release, or <see langword="null"/> when neither LuxDSP nor LuxPlayer has one</returns>
    public async Task<LuxRelease?> LatestAsync(CancellationToken cancellation)
    {
        (IReadOnlyList<GitHubRelease> dsp, IReadOnlyList<GitHubRelease> player) = await this.ListAsync(cancellation);
        return Latest(dsp, player, this._playerAsset);
    }

    /// <summary>
    /// The latest release of LuxDSP and the latest of LuxPlayer
    /// </summary>
    /// <param name="dsp">The releases of LuxDSP</param>
    /// <param name="player">The releases of LuxPlayer</param>
    /// <param name="playerAsset">The LuxPlayer archive of this system</param>
    /// <returns>The release, or <see langword="null"/> when neither has one</returns>
    internal static LuxRelease? Latest(IReadOnlyList<GitHubRelease> dsp, IReadOnlyList<GitHubRelease> player, string playerAsset)
    {
        GitHubRelease? latestDsp = dsp.MaxBy(release => release.Version);
        GitHubRelease? latestPlayer = player.MaxBy(release => release.Version);
        return latestDsp is null && latestPlayer is null
            ? null
            : new LuxRelease(
                latestDsp?.Version,
                latestPlayer?.Version,
                latestPlayer?.Assets.GetValueOrDefault(playerAsset),
                latestPlayer?.Assets.GetValueOrDefault(ChecksumsAsset));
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
/// A release of Lux
/// </summary>
/// <param name="DspVersion">The latest version of LuxDSP, when it has one</param>
/// <param name="PlayerVersion">The latest version of LuxPlayer, when it has one</param>
/// <param name="PlayerArchive">The LuxPlayer archive of this system, when the release has it</param>
/// <param name="PlayerChecksums">The checksums of the LuxPlayer release, when it has them</param>
public sealed record LuxRelease(SemanticVersion? DspVersion, SemanticVersion? PlayerVersion, Uri? PlayerArchive, Uri? PlayerChecksums)
{
    /// <summary>
    /// The version of a service of the release
    /// </summary>
    /// <param name="id">LuxDSP or LuxPlayer</param>
    /// <returns>The version, when the service has one</returns>
    public SemanticVersion? VersionOf(ServiceId id) => id == ServiceId.LuxDsp ? this.DspVersion : this.PlayerVersion;

    /// <summary>
    /// The versions of the release, in a line
    /// </summary>
    /// <returns>The version of LuxDSP and of LuxPlayer</returns>
    public override string ToString() => $"LuxDSP {this.DspVersion?.ToString() ?? "—"} · LuxPlayer {this.PlayerVersion?.ToString() ?? "—"}";
}
