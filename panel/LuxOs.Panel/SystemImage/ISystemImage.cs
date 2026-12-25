using LuxOs.Panel.Releases;

namespace LuxOs.Panel.SystemImage;

/// <summary>
/// The system image of the host, Lux OS, in two slots: the system runs from one, an update writes the other and the
/// next boot starts it
/// </summary>
public interface ISystemImage
{
    #region Methods

    /// <summary>
    /// The version the system runs
    /// </summary>
    /// <param name="cancellation">Cancels the reading</param>
    /// <returns>The version, or <see langword="null"/> when the system declares none</returns>
    Task<SemanticVersion?> InstalledVersionAsync(CancellationToken cancellation);

    /// <summary>
    /// The state of the slots
    /// </summary>
    /// <param name="cancellation">Cancels the reading</param>
    /// <returns>The slots</returns>
    Task<SlotOverview> SlotsAsync(CancellationToken cancellation);

    /// <summary>
    /// Reads a bundle and checks its signature against the keyring of the system
    /// </summary>
    /// <param name="bundle">The bundle, a path of the host</param>
    /// <param name="cancellation">Cancels the reading</param>
    /// <returns>What the bundle declares</returns>
    /// <exception cref="HostSystem.HostCommandException">The bundle is not one, or its signature does not hold</exception>
    Task<BundleInfo> InspectAsync(string bundle, CancellationToken cancellation);

    /// <summary>
    /// Installs a bundle in the slot the system does not run from, which the next boot starts
    /// </summary>
    /// <param name="bundle">The bundle, a path of the host</param>
    /// <param name="progress">Receives the percentage of the installation</param>
    /// <param name="cancellation">Cancels the wait for the installation</param>
    /// <returns>A task that completes when the slot holds the new system</returns>
    Task InstallAsync(string bundle, Action<int> progress, CancellationToken cancellation);

    /// <summary>
    /// Restarts the host
    /// </summary>
    /// <param name="cancellation">Cancels the request</param>
    /// <returns>A task that completes when the restart started</returns>
    Task RebootAsync(CancellationToken cancellation);

    /// <summary>
    /// Shuts the host down
    /// </summary>
    /// <param name="cancellation">Cancels the request</param>
    /// <returns>A task that completes when the shutdown started</returns>
    Task ShutDownAsync(CancellationToken cancellation);

    #endregion
}
