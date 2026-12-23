using LuxOs.Panel.Catalog;

namespace LuxOs.Panel.Releases;

/// <summary>
/// A service released with Lux, at its version in a release of Lux
/// </summary>
public interface ILuxComponent
{
    #region Methods

    /// <summary>
    /// The version installed
    /// </summary>
    /// <param name="cancellation">Cancels the request</param>
    /// <returns>The version, or <see langword="null"/> when the service is not installed</returns>
    Task<SemanticVersion?> InstalledVersionAsync(CancellationToken cancellation);

    /// <summary>
    /// Installs its version in a release of Lux in place of the one installed, if any
    /// </summary>
    /// <param name="release">The release of Lux</param>
    /// <param name="cancellation">Cancels the installation</param>
    /// <returns>A task that completes when the service runs the version</returns>
    Task InstallAsync(LuxRelease release, CancellationToken cancellation);

    #endregion

    #region Properties

    /// <summary>
    /// The service
    /// </summary>
    ServiceId Id { get; }

    #endregion
}
