using LuxOs.Panel.Catalog;
using LuxOs.Panel.Releases;

namespace LuxOs.Panel.Containers;

/// <summary>
/// A service of Lux in a container: its image tag is its version in a release of Lux
/// </summary>
/// <param name="containers">The containers of the services</param>
/// <param name="entry">The service</param>
public sealed class LuxContainerComponent(ContainerServices containers, CatalogEntry entry) : ILuxComponent
{
    #region Fields

    /// <summary>
    /// The container of the service
    /// </summary>
    private readonly ContainerBlueprint _blueprint = entry.Container!;

    #endregion

    #region Public methods

    /// <inheritdoc />
    public async Task<SemanticVersion?> InstalledVersionAsync(CancellationToken cancellation) =>
        SemanticVersion.TryParse(await containers.InstalledTagAsync(this._blueprint, cancellation), out SemanticVersion version) ? version : null;

    /// <inheritdoc />
    public async Task InstallAsync(LuxRelease release, CancellationToken cancellation)
    {
        SemanticVersion version = release.VersionOf(this.Id) ?? throw new InvalidOperationException($"{entry.Name} has not been released");
        if (await containers.InstalledTagAsync(this._blueprint, cancellation) is null)
            await containers.InstallAsync(this.Id, this._blueprint, version.ToString(), cancellation);
        else
            await containers.UpdateAsync(this.Id, this._blueprint, version.ToString(), cancellation);
    }

    #endregion

    #region Properties

    /// <inheritdoc />
    public ServiceId Id => entry.Id;

    #endregion
}
