using LuxOs.Panel.Catalog;
using LuxOs.Panel.Releases;

namespace LuxOs.Panel.Containers;

/// <summary>
/// LuxDSP as a service of Lux: its image tag is the version of Lux
/// </summary>
public sealed class LuxDspComponent : ILuxComponent
{
    #region Fields

    /// <summary>
    /// The containers of the services
    /// </summary>
    private readonly ContainerServices _containers;

    /// <summary>
    /// The container of LuxDSP
    /// </summary>
    private readonly ContainerBlueprint _blueprint;

    #endregion

    #region Constructor

    /// <summary>
    /// Creates the component
    /// </summary>
    /// <param name="containers">The containers of the services</param>
    /// <param name="catalog">The catalog, with the container of LuxDSP</param>
    public LuxDspComponent(ContainerServices containers, ServiceCatalog catalog)
    {
        this._containers = containers;
        this._blueprint = catalog[ServiceId.LuxDsp].Container!;
    }

    #endregion

    #region Public methods

    /// <inheritdoc />
    public async Task<SemanticVersion?> InstalledVersionAsync(CancellationToken cancellation) =>
        SemanticVersion.TryParse(await this._containers.InstalledTagAsync(this._blueprint, cancellation), out SemanticVersion version) ? version : null;

    /// <inheritdoc />
    public async Task InstallAsync(LuxRelease release, CancellationToken cancellation)
    {
        SemanticVersion version = release.DspVersion ?? throw new InvalidOperationException("LuxDSP is not released");
        if (await this._containers.InstalledTagAsync(this._blueprint, cancellation) is null)
            await this._containers.InstallAsync(this.Id, this._blueprint, version.ToString(), cancellation);
        else
            await this._containers.UpdateAsync(this.Id, this._blueprint, version.ToString(), cancellation);
    }

    #endregion

    #region Properties

    /// <inheritdoc />
    public ServiceId Id => ServiceId.LuxDsp;

    #endregion
}
