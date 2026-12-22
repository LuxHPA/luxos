using LuxOs.Panel.Catalog;

namespace LuxOs.Panel.Releases;

/// <summary>
/// The services released with Lux, LuxDSP and LuxPlayer, which the appliance keeps at one version of Lux
/// </summary>
public sealed class LuxSuite
{
    #region Fields

    /// <summary>
    /// The services
    /// </summary>
    private readonly IReadOnlyList<ILuxComponent> _components;

    #endregion

    #region Constructor

    /// <summary>
    /// Creates the suite
    /// </summary>
    /// <param name="components">The services released with Lux</param>
    public LuxSuite(IEnumerable<ILuxComponent> components)
    {
        this._components = components.ToList();
    }

    #endregion

    #region Public methods

    /// <summary>
    /// The service of the suite
    /// </summary>
    /// <param name="id">The service</param>
    /// <returns>The service</returns>
    public ILuxComponent this[ServiceId id] => this._components.Single(component => component.Id == id);

    /// <summary>
    /// The versions installed
    /// </summary>
    /// <param name="cancellation">Cancels the requests</param>
    /// <returns>The version of each service, <see langword="null"/> for a service not installed</returns>
    public async Task<IReadOnlyDictionary<ServiceId, SemanticVersion?>> InstalledVersionsAsync(CancellationToken cancellation)
    {
        Dictionary<ServiceId, SemanticVersion?> versions = [];
        foreach (ILuxComponent component in this._components)
            versions[component.Id] = await component.InstalledVersionAsync(cancellation);
        return versions;
    }

    /// <summary>
    /// The version a service of the suite installs: the one of the other services installed, otherwise the latest
    /// </summary>
    /// <param name="id">The service to install</param>
    /// <param name="latest">The latest version of Lux</param>
    /// <param name="cancellation">Cancels the requests</param>
    /// <returns>The version to install</returns>
    public async Task<SemanticVersion> VersionToInstallAsync(ServiceId id, SemanticVersion latest, CancellationToken cancellation)
    {
        foreach (ILuxComponent component in this._components.Where(component => component.Id != id))
        {
            if (await component.InstalledVersionAsync(cancellation) is SemanticVersion installed)
                return installed;
        }
        return latest;
    }

    /// <summary>
    /// Moves every installed service of the suite to a version of Lux; a service not installed stays so
    /// </summary>
    /// <param name="release">The version of Lux</param>
    /// <param name="cancellation">Cancels the installations</param>
    /// <returns>A task that completes when every installed service runs the version</returns>
    public async Task UpdateAsync(LuxRelease release, CancellationToken cancellation)
    {
        foreach (ILuxComponent component in this._components)
        {
            SemanticVersion? installed = await component.InstalledVersionAsync(cancellation);
            if (installed is not null && installed != release.Version)
                await component.InstallAsync(release, cancellation);
        }
    }

    #endregion
}
