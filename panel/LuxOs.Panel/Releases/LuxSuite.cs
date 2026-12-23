using LuxOs.Panel.Catalog;

namespace LuxOs.Panel.Releases;

/// <summary>
/// The services released with Lux, LuxDSP and LuxPlayer, which the appliance keeps at their latest releases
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

    #endregion
}
