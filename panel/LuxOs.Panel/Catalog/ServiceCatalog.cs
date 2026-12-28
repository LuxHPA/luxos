using System.Runtime.InteropServices;
using LuxOs.Panel.Configuration;
using LuxOs.Panel.HostSystem;
using LuxOs.Panel.Setup;
using Microsoft.Extensions.Options;

namespace LuxOs.Panel.Catalog;

/// <summary>
/// The fixed catalog of the services and its rules, with the services this appliance can run: Roon Server on x64 only, for
/// which Roon Labs publishes its image
/// </summary>
public sealed class ServiceCatalog
{
    #region Static fields

    /// <summary>
    /// The services in the order the pages show them
    /// </summary>
    private static readonly ServiceId[] s_shown = [ServiceId.Panel, ServiceId.LuxDsp, ServiceId.LuxPlayer, ServiceId.LuxController, ServiceId.Lms, ServiceId.Roon, ServiceId.Caddy];

    #endregion

    #region Fields

    /// <summary>
    /// The services of every appliance: a restored configuration and its alerts also name one this appliance cannot run
    /// </summary>
    private readonly IReadOnlyList<CatalogEntry> _all;

    #endregion

    #region Constructor

    /// <summary>
    /// Creates the catalog
    /// </summary>
    /// <param name="options">The settings of the panel</param>
    /// <param name="appliance">The configuration of the appliance</param>
    /// <param name="platform">The machine of the appliance</param>
    public ServiceCatalog(IOptions<PanelOptions> options, ApplianceStore appliance, HostPlatform platform)
    {
        PanelOptions settings = options.Value;
        this._all =
        [
            new CatalogEntry(ServiceId.LuxDsp, "LuxDSP", true, false, settings.LuxDspPort, UpdatePolicy.Lux, new LuxDspBlueprint(settings, appliance, platform)),
            new CatalogEntry(ServiceId.LuxPlayer, "LuxPlayer", true, false, null, UpdatePolicy.Lux, null),
            new CatalogEntry(ServiceId.LuxController, "LuxController", true, false, settings.LuxControllerPort, UpdatePolicy.Lux, new LuxControllerBlueprint(settings, appliance)),
            new CatalogEntry(ServiceId.Lms, "LMS", true, true, 9000, UpdatePolicy.Image, new LmsBlueprint(settings)),
            new CatalogEntry(ServiceId.Roon, "Roon Server", true, true, null, UpdatePolicy.Image, new RoonBlueprint(settings)),
            new CatalogEntry(ServiceId.Caddy, "Webserver", false, false, null, UpdatePolicy.Image, new CaddyBlueprint(settings)),
            new CatalogEntry(ServiceId.Panel, "LuxAdmin", false, false, null, UpdatePolicy.Image, null),
        ];
        this.Entries = this._all.Where(entry => entry.Id != ServiceId.Roon || platform.Architecture == Architecture.X64).ToList();
    }

    #endregion

    #region Public methods

    /// <summary>
    /// A service, whether or not this appliance can run it
    /// </summary>
    /// <param name="id">The service</param>
    /// <returns>Its entry</returns>
    public CatalogEntry this[ServiceId id] => this._all.Single(entry => entry.Id == id);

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
    /// The services this appliance can run, in the order they are installed
    /// </summary>
    public IReadOnlyList<CatalogEntry> Entries { get; }

    /// <summary>
    /// The folders of the data of the services this appliance cannot run
    /// </summary>
    public IReadOnlyList<string> UnusableData => this._all.Except(this.Entries).Select(entry => entry.Container?.DataFolder).OfType<string>().ToList();

    /// <summary>
    /// The services in the order the pages show them, after Lux OS
    /// </summary>
    public IEnumerable<ServiceId> Shown => s_shown.Where(id => this.Entries.Any(entry => entry.Id == id));

    #endregion
}
