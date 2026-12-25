using LuxOs.Panel.Configuration;
using Microsoft.Extensions.Options;

namespace LuxOs.Panel.Releases;

/// <summary>
/// The releases of Lux OS, the system image of the appliance
/// </summary>
public interface ISystemReleases
{
    #region Methods

    /// <summary>
    /// The most recent release
    /// </summary>
    /// <param name="cancellation">Cancels the requests</param>
    /// <returns>The release, or <see langword="null"/> when none is published</returns>
    Task<SystemRelease?> LatestAsync(CancellationToken cancellation);

    #endregion
}

/// <summary>
/// The releases of Lux OS on GitHub: each one carries the RAUC bundle <c>luxos-&lt;version&gt;.raucb</c> of the PC and
/// <c>luxos-rpi-&lt;version&gt;.raucb</c> of the Raspberry Pi with their digests in <c>SHA256SUMS</c>
/// </summary>
public sealed class LuxOsReleases : ISystemReleases
{
    #region Constants

    /// <summary>
    /// The repository of the releases
    /// </summary>
    private const string Repository = "luxos";

    #endregion

    #region Fields

    /// <summary>
    /// The releases on GitHub
    /// </summary>
    private readonly GitHubReleases _github;

    /// <summary>
    /// The name of the bundles of this appliance, before their version
    /// </summary>
    private readonly string _bundle;

    #endregion

    #region Constructor

    /// <summary>
    /// Creates the reader
    /// </summary>
    /// <param name="github">The releases on GitHub</param>
    /// <param name="options">The settings of the panel, with what the appliance runs</param>
    public LuxOsReleases(GitHubReleases github, IOptions<PanelOptions> options)
    {
        this._github = github;
        this._bundle = options.Value.PlayerOnly ? "luxos-rpi" : "luxos";
    }

    #endregion

    #region Public methods

    /// <inheritdoc />
    public async Task<SystemRelease?> LatestAsync(CancellationToken cancellation)
    {
        GitHubRelease? latest = (await this._github.ListAsync(Repository, cancellation)).MaxBy(release => release.Version);
        return latest is null ? null : Describe(latest, this._bundle);
    }

    /// <summary>
    /// The bundle of a release of Lux OS and its checksums
    /// </summary>
    /// <param name="release">The release</param>
    /// <param name="name">The name of the bundle, before its version</param>
    /// <returns>The release of the system</returns>
    /// <exception cref="InvalidOperationException">The release lacks the bundle or the checksums</exception>
    internal static SystemRelease Describe(GitHubRelease release, string name)
    {
        string bundle = $"{name}-{release.Version}.raucb";
        if (!release.Assets.TryGetValue(bundle, out Uri? bundleUri) || !release.Assets.TryGetValue(LuxReleases.ChecksumsAsset, out Uri? checksums))
            throw new InvalidOperationException($"Lux OS {release.Version} has no {bundle} with {LuxReleases.ChecksumsAsset}");

        return new SystemRelease(release.Version, bundle, bundleUri, checksums);
    }

    #endregion
}

/// <summary>
/// A release of Lux OS
/// </summary>
/// <param name="Version">Its version</param>
/// <param name="BundleName">The file name of its RAUC bundle, as <c>SHA256SUMS</c> names it</param>
/// <param name="Bundle">The download of the bundle</param>
/// <param name="Checksums">The download of its <c>SHA256SUMS</c></param>
public sealed record SystemRelease(SemanticVersion Version, string BundleName, Uri Bundle, Uri Checksums);
