using LuxOs.Panel.Configuration;
using LuxOs.Panel.Setup;
using Microsoft.Extensions.Options;

namespace LuxOs.Panel.Catalog;

/// <summary>
/// The fixed catalog of the services of the appliance and its rules; an appliance that runs LuxPlayer alone has it with
/// Admin, which there comes with Lux OS
/// </summary>
public sealed class ServiceCatalog
{
    #region Static fields

    /// <summary>
    /// The services in the order the pages show them
    /// </summary>
    private static readonly ServiceId[] s_shown = [ServiceId.Panel, ServiceId.LuxDsp, ServiceId.LuxPlayer, ServiceId.Lms, ServiceId.Roon, ServiceId.Caddy];

    #endregion

    #region Constructor

    /// <summary>
    /// Creates the catalog
    /// </summary>
    /// <param name="options">The settings of the panel</param>
    /// <param name="appliance">The configuration of the appliance</param>
    public ServiceCatalog(IOptions<PanelOptions> options, ApplianceStore appliance)
    {
        PanelOptions settings = options.Value;
        if (settings.PlayerOnly)
        {
            this.Entries =
            [
                new CatalogEntry(ServiceId.LuxPlayer, "LuxPlayer", false, false, null, UpdatePolicy.Lux, null),
                new CatalogEntry(ServiceId.Panel, "Admin", false, false, null, UpdatePolicy.System, null),
            ];
            return;
        }

        this.Entries =
        [
            new CatalogEntry(ServiceId.LuxDsp, "LuxDSP", true, false, 8790, UpdatePolicy.Lux, new LuxDspBlueprint(settings, appliance)),
            new CatalogEntry(ServiceId.LuxPlayer, "LuxPlayer", true, false, null, UpdatePolicy.Lux, null),
            new CatalogEntry(ServiceId.Lms, "LMS", true, true, 9000, UpdatePolicy.Image, new LmsBlueprint(settings)),
            new CatalogEntry(ServiceId.Roon, "Roon Server", true, true, null, UpdatePolicy.Image, new RoonBlueprint(settings)),
            new CatalogEntry(ServiceId.Caddy, "Webserver", false, false, null, UpdatePolicy.Image, new CaddyBlueprint(settings)),
            new CatalogEntry(ServiceId.Panel, "Admin", false, false, null, UpdatePolicy.Image, null),
        ];
    }

    #endregion

    #region Public methods

    /// <summary>
    /// A service of the catalog
    /// </summary>
    /// <param name="id">The service</param>
    /// <returns>Its entry</returns>
    public CatalogEntry this[ServiceId id] => this.Entries.Single(entry => entry.Id == id);

    /// <summary>
    /// The installed service that stops another from being installed: the other media server
    /// </summary>
    /// <param name="id">The service to install</param>
    /// <param name="installed">The services installed</param>
    /// <returns>The service in the way, or <see langword="null"/> when none is</returns>
    public CatalogEntry? Blocker(ServiceId id, IEnumerable<ServiceId> installed)
    {
        CatalogEntry wanted = this[id];
        return wanted.MediaServer
            ? installed.Select(other => this[other]).FirstOrDefault(other => other.Id != id && other.MediaServer)
            : null;
    }

    #endregion

    #region Properties

    /// <summary>
    /// The services, in the order the panel shows them
    /// </summary>
    public IReadOnlyList<CatalogEntry> Entries { get; }

    /// <summary>
    /// The services in the order the pages show them, after Lux OS
    /// </summary>
    public IEnumerable<ServiceId> Shown => s_shown.Where(id => this.Entries.Any(entry => entry.Id == id));

    #endregion
}
