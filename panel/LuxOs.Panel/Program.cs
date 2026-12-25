// Lux OS panel
//
// The admin panel of the appliance, on the home network only and without a login: until the first setup is complete
// it runs the setup, which names the appliance, sets its network, its layout, its music, its media server and the
// graphics card of LuxDSP, or restores a backup; then it installs, uninstalls and updates the services of the catalog
// through the Docker Engine of the host and systemd, looks after the archives, the disks and the sources of music, the
// remote access to LuxDSP and the backups, updates Lux OS from its releases or from a bundle uploaded from a computer,
// and shows the statistics, the alerts and the SSH access for assistance. With the arguments
// "replace <container> <image>" it is instead the short-lived container that puts a new version of the panel in place
// of the running one

using System.Globalization;
using LuxOs.Panel.Alerts;
using LuxOs.Panel.Backup;
using LuxOs.Panel.Catalog;
using LuxOs.Panel.Components;
using LuxOs.Panel.Configuration;
using LuxOs.Panel.Containers;
using LuxOs.Panel.Graphics;
using LuxOs.Panel.HostSystem;
using LuxOs.Panel.Interface;
using LuxOs.Panel.Network;
using LuxOs.Panel.Operations;
using LuxOs.Panel.Player;
using LuxOs.Panel.Releases;
using LuxOs.Panel.RemoteAccess;
using LuxOs.Panel.Setup;
using LuxOs.Panel.Stats;
using LuxOs.Panel.Storage;
using LuxOs.Panel.Support;
using LuxOs.Panel.SystemImage;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Localization;
using Microsoft.Extensions.Options;

if (args is [PanelUpdate.ReplaceCommand, string container, string image])
{
    IOptions<PanelOptions> defaults = Options.Create(new PanelOptions());
    using DockerHost docker = new DockerHost(defaults);
    await new PanelUpdate(docker, new ContainerServices(docker), defaults).ReplaceAsync(container, image, CancellationToken.None);
    return 0;
}

// The files of the interface are found next to the executable, whatever the working directory
WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = args, ContentRootPath = AppContext.BaseDirectory });
builder.WebHost.UseStaticWebAssets();
builder.Services.Configure<PanelOptions>(builder.Configuration.GetSection(PanelOptions.Section));
// The folders are handed to Docker, which takes absolute paths only
builder.Services.PostConfigure<PanelOptions>(options =>
{
    options.DataRoot = Path.GetFullPath(options.DataRoot);
    options.MusicPath = Path.GetFullPath(options.MusicPath);
});
// The time zone of the media servers and of the pages is the one of the appliance once the first setup set it
builder.Services.PostConfigure<PanelOptions>(options =>
{
    if (new ApplianceStore(Options.Create(options)).Current.TimeZone is string zone)
    {
        options.TimeZone = zone;
        HostClock.Follow(zone);
    }
});

// The keys that protect the circuits and the forms stay in the data of the panel, so a new container of the panel reads
// what the previous one wrote
builder.Services.AddDataProtection()
    .SetApplicationName("luxos-panel")
    .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(
        Path.GetFullPath(builder.Configuration.GetSection(PanelOptions.Section).Get<PanelOptions>()?.DataRoot ?? new PanelOptions().DataRoot),
        "panel",
        "keys")));

// The pages, in English or Italian as the browser prefers
builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddLocalization();
builder.Services.Configure<RequestLocalizationOptions>(options =>
{
    CultureInfo[] cultures = [new CultureInfo("en"), new CultureInfo("it")];
    options.DefaultRequestCulture = new RequestCulture("en");
    options.SupportedCultures = cultures;
    options.SupportedUICultures = cultures;
    options.RequestCultureProviders = [new AcceptLanguageHeaderRequestCultureProvider()];
});
builder.Services.AddScoped<PageScript>();
builder.Services.AddScoped<ThemeChoice>();
builder.Services.AddScoped<Toasts>();

// The clients of the web: GitHub for the releases of Lux and Lux OS, the registries of the images and the downloads of
// LuxPlayer and of the system bundles
WebClients clients = new WebClients();
builder.Services.AddSingleton(new GitHubReleases(clients.GitHub));
builder.Services.AddSingleton(new ImageRegistry(clients.Web));
builder.Services.AddSingleton<LuxReleases>();

// The services of the appliance
builder.Services.AddSingleton<ApplianceStore>();
builder.Services.AddSingleton<ServiceCatalog>();
builder.Services.AddSingleton<DockerHost>();
builder.Services.AddSingleton<ContainerServices>();
builder.Services.AddSingleton<PanelUpdate>();
if (OperatingSystem.IsLinux())
    builder.Services.AddSingleton<IUnitManager, SystemdUnitManager>();
else
    builder.Services.AddSingleton<IUnitManager, UnmanagedUnits>();
builder.Services.AddSingleton(services => new LuxPlayerInstaller(
    clients.Web,
    services.GetRequiredService<IUnitManager>(),
    services.GetRequiredService<IOptions<PanelOptions>>()));
builder.Services.AddSingleton<LuxDspComponent>();
builder.Services.AddSingleton(services => new LuxSuite(
    [services.GetRequiredService<LuxDspComponent>(), services.GetRequiredService<LuxPlayerInstaller>()]));
builder.Services.AddSingleton<ServiceBoard>();
builder.Services.AddHostedService<ConsoleServiceList>();
builder.Services.AddSingleton<ServiceOperations>();
builder.Services.AddHostedService<InterruptedUpdates>();
builder.Services.AddSingleton<UpdateCheck>();
builder.Services.AddSingleton(services => ActivatorUtilities.CreateInstance<SystemUpdate>(services, clients.Web));
builder.Services.AddSingleton<BundleUpload>();
builder.Services.AddHostedService(services => services.GetRequiredService<BundleUpload>());
builder.Services.AddSingleton<AlertBoard>();
builder.Services.AddSingleton<DiskSpaces>();
builder.Services.AddSingleton<MusicSpaces>();
builder.Services.AddSingleton<ProcessorTemperature>();
if (OperatingSystem.IsLinux())
    builder.Services.AddSingleton<IHostMetrics, ProcHostMetrics>();
else
    builder.Services.AddSingleton<IHostMetrics, DiskOnlyMetrics>();
builder.Services.AddSingleton<StatsMonitor>();

// The first setup, with the host it configures: its network, its name and time zone, its disks and its graphics cards.
// A development run on another system gets stand-ins of the host, which a release build does not contain
builder.Services.AddSingleton<LuxDspClient>();
builder.Services.AddSingleton<LmsClient>();
builder.Services.AddSingleton<ApplianceTimeZone>();
builder.Services.AddSingleton<SetupWizard>();
builder.Services.AddSingleton<NetworkChanges>();

// The storage, with its alerts; the remote access; the backups on their schedule and their restore; Lux OS, with its
// slots and its releases
builder.Services.AddSingleton<MusicLibrary>();
builder.Services.AddSingleton<StorageOverview>();
builder.Services.AddSingleton<IAlertSource>(services => services.GetRequiredService<StorageOverview>());
builder.Services.AddSingleton(services => ActivatorUtilities.CreateInstance<RemoteAccessService>(services, clients.Web));
builder.Services.AddSingleton<BackupService>();
builder.Services.AddHostedService(services => services.GetRequiredService<BackupService>());
builder.Services.AddSingleton<BackupRestore>();
#if DEBUG
if (builder.Environment.IsDevelopment() && !OperatingSystem.IsLinux())
    LuxOs.Panel.Development.HostStandIns.Add(builder.Services);
else
#endif
{
    builder.Services.AddSingleton<HostShell>();
    builder.Services.AddSingleton<SystemBus>();
    builder.Services.AddSingleton<INetworkSettings, NetworkManagerSettings>();
    builder.Services.AddSingleton<IHostIdentity, SystemdHostIdentity>();
    builder.Services.AddSingleton<IDiskInventory, LsblkDiskInventory>();
    builder.Services.AddSingleton<IMusicStorage, HostMusicStorage>();
    builder.Services.AddSingleton<IGraphicsCards, SysfsGraphicsCards>();
    builder.Services.AddSingleton<ZfsArchiveHost>();
    builder.Services.AddSingleton<IArchiveHost>(services => services.GetRequiredService<ZfsArchiveHost>());
    builder.Services.AddSingleton<IDiskHealthReader>(services => services.GetRequiredService<ZfsArchiveHost>());
    builder.Services.AddHostedService<StorageMaintenance>();
    builder.Services.AddSingleton<IRemoteHost, HostRemoteAccess>();
    builder.Services.AddSingleton<IBackupStorage, HostBackupStorage>();
    builder.Services.AddSingleton<ISystemImage, RaucSystemImage>();
    builder.Services.AddSingleton<ISystemReleases, LuxOsReleases>();
    builder.Services.AddSingleton<ISupportAccess, HostSupportAccess>();
}

WebApplication app = builder.Build();
app.UseRequestLocalization();
app.UseAntiforgery();
app.MapStaticAssets();
BundleUploadEndpoints.Map(app);
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();
await app.RunAsync();
return 0;
