using System.Runtime.InteropServices;
using LuxHPA.Api;
using LuxOs.Panel.Configuration;
using LuxOs.Panel.HostSystem;
using LuxOs.Panel.Setup;
using Microsoft.Extensions.Options;

namespace LuxOs.Panel.Catalog;

/// <summary>
/// The fixed catalog of the services and its rules, with the services this appliance can run
/// </summary>
public sealed class ServiceCatalog
{
    #region Constants

    /// <summary>
    /// The port of the SlimProto stream of a media server
    /// </summary>
    private const ushort SlimProtoPort = 3483;

    /// <summary>
    /// The address of a media server for the LuxDSP of the same host
    /// </summary>
    private const string LocalHost = "127.0.0.1";

    /// <summary>
    /// The folder of Plex Media Server, under the data of the appliance
    /// </summary>
    private const string PlexData = "plex/config/Library/Application Support/Plex Media Server";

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
        TransportSettings stream = new TransportSettings.SlimProto(SlimProtoPort);
        this.All =
        [
            new CatalogEntry(ServiceId.LuxDsp, "LuxDSP", UpdatePolicy.Lux, new LuxDspBlueprint(settings, appliance, platform))
            {
                Description = "dsp",
                WebPort = settings.LuxDspPort,
                ReleaseRepository = "luxdsp",
                ConsoleName = "luxdsp",
                WritesData = true,
            },
            // The restore installs the program of LuxPlayer for its machine
            new CatalogEntry(ServiceId.LuxPlayer, "LuxPlayer", UpdatePolicy.Lux, null)
            {
                Description = "player",
                ReleaseRepository = "luxplayer",
                BackupExcluded = ["luxplayer", "luxplayer.download"],
            },
            new CatalogEntry(ServiceId.LuxController, "LuxController", UpdatePolicy.Lux,
                new LuxControllerBlueprint(settings, appliance))
            {
                Description = "controller",
                WebPort = settings.LuxControllerPort,
                ReleaseRepository = "luxcontroller",
                ConsoleName = "luxcontroller",
                WritesData = true,
            },
            // LMS keeps its plugins in its cache, installed and downloaded for its next start, and drops from its list
            // a plugin it does not find there
            new CatalogEntry(ServiceId.Lms, "LMS", UpdatePolicy.Image, new LmsBlueprint(settings))
            {
                Description = "mediaServer",
                WebPort = LmsBlueprint.WebPort,
                Source = new SourceUpdate.Lms(LocalHost, stream, new LmsControlUpdate(LmsBlueprint.WebPort)),
                ConsoleName = "lms",
                WritesData = true,
                BackupExcluded = ["lms/config/cache", "lms/config/logs"],
                BackupKept = ["lms/config/cache/DownloadedPlugins", "lms/config/cache/InstalledPlugins"],
            },
            // The container of Roon Server downloads its program again; Roon Labs publishes its image for x64
            new CatalogEntry(ServiceId.Roon, "Roon Server", UpdatePolicy.Image, new RoonBlueprint(settings))
            {
                Description = "mediaServer",
                Architecture = Architecture.X64,
                AccessText = "setup.summary.roonApp",
                Source = new SourceUpdate.Roon(LocalHost, stream, null),
                ConsoleName = "roon",
                WritesData = true,
                BackupExcluded =
                [
                    "roon/app",
                    "roon/database/RoonServer/Cache",
                    "roon/database/RoonServer/Logs",
                    "roon/database/RAATServer/Logs",
                    "roon/database/RoonGoer/Logs",
                ],
            },
            new CatalogEntry(ServiceId.Navidrome, "Navidrome", UpdatePolicy.Image, new NavidromeBlueprint(settings))
            {
                Description = "mediaServer",
                WebPort = NavidromeBlueprint.WebPort,
                ProposedSource = Proposed("opensubsonic", NavidromeBlueprint.WebPort),
                ConsoleName = "navidrome",
                WritesData = true,
                BackupExcluded = ["navidrome/cache"],
            },
            new CatalogEntry(ServiceId.Jellyfin, "Jellyfin", UpdatePolicy.Image, new JellyfinBlueprint(settings))
            {
                Description = "mediaServer",
                WebPort = JellyfinBlueprint.WebPort,
                ProposedSource = Proposed("jellyfin", JellyfinBlueprint.WebPort),
                ConsoleName = "jellyfin",
                WritesData = true,
                BackupExcluded = ["jellyfin/cache", "jellyfin/config/log"],
            },
            // The page at its web path claims a new server for the account of the person
            new CatalogEntry(ServiceId.Plex, "Plex Media Server", UpdatePolicy.Image, new PlexBlueprint(settings))
            {
                Description = "mediaServer",
                WebPort = PlexBlueprint.WebPort,
                WebPath = "web",
                ProposedSource = Proposed("plex", PlexBlueprint.WebPort),
                ConsoleName = "plex",
                WritesData = true,
                BackupExcluded =
                [
                    "plex/transcode",
                    $"{PlexData}/Cache",
                    $"{PlexData}/Crash Reports",
                    $"{PlexData}/Logs",
                    $"{PlexData}/Plug-in Support/Caches",
                    $"{PlexData}/Updates",
                ],
            },
            new CatalogEntry(ServiceId.Caddy, "Webserver", UpdatePolicy.Image, new CaddyBlueprint(settings)),
            new CatalogEntry(ServiceId.Panel, "LuxAdmin", UpdatePolicy.Image, null),
        ];
        this.Entries = this.All
            .Where(entry => entry.Architecture is null || entry.Architecture == platform.Architecture)
            .ToList();
    }

    #endregion

    #region Public methods

    /// <summary>
    /// A service, whether or not this appliance can run it
    /// </summary>
    /// <param name="id">The service</param>
    /// <returns>Its entry</returns>
    public CatalogEntry this[ServiceId id] => this.All.Single(entry => entry.Id == id);

    /// <summary>
    /// The installed service that stops another from being installed: another media server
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

    #region Private methods

    /// <summary>
    /// What LuxDSP proposes for a media server with accounts
    /// </summary>
    /// <param name="kind">The kind of the source</param>
    /// <param name="port">The port of the media server</param>
    /// <returns>The proposal</returns>
    private static ProposedSource Proposed(string kind, ushort port) =>
        new ProposedSource(kind, $"http://{LocalHost}:{port}");

    #endregion

    #region Properties

    /// <summary>
    /// The services of every appliance: a restored configuration and its alerts also name one this appliance cannot run
    /// </summary>
    public IReadOnlyList<CatalogEntry> All { get; }

    /// <summary>
    /// The services this appliance can run, in the order they are installed
    /// </summary>
    public IReadOnlyList<CatalogEntry> Entries { get; }

    /// <summary>
    /// The folders of the data of the services this appliance cannot run
    /// </summary>
    public IReadOnlyList<string> UnusableData => this.All.Except(this.Entries).Select(entry => entry.Container?.DataFolder).OfType<string>().ToList();

    /// <summary>
    /// The services in the order the pages show them, after Lux OS: the panel, then the others as they are installed
    /// </summary>
    public IEnumerable<ServiceId> Shown => this.Entries.Select(entry => entry.Id).OrderBy(id => id != ServiceId.Panel);

    #endregion
}
