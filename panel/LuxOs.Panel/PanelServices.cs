using System.Runtime.InteropServices;
using LuxOs.Panel.Alerts;
using LuxOs.Panel.Backup;
using LuxOs.Panel.Catalog;
using LuxOs.Panel.Configuration;
using LuxOs.Panel.Containers;
using LuxOs.Panel.Graphics;
using LuxOs.Panel.HostSystem;
using LuxOs.Panel.Network;
using LuxOs.Panel.Operations;
using LuxOs.Panel.Player;
using LuxOs.Panel.Releases;
using LuxOs.Panel.RemoteAccess;
using LuxOs.Panel.Setup;
using LuxOs.Panel.Sound;
using LuxOs.Panel.Stats;
using LuxOs.Panel.Storage;
using LuxOs.Panel.Support;
using LuxOs.Panel.SystemImage;

namespace LuxOs.Panel;

/// <summary>
/// The services of the panel: its own, the same on every machine, then the host it runs on
/// </summary>
public static class PanelServices
{
    #region Public methods

    /// <summary>
    /// Registers the services
    /// </summary>
    /// <param name="services">The services of the panel</param>
    /// <param name="sampleHost">Whether a sample host takes the place of the one the panel runs on, which a release build does not contain</param>
    public static void Add(IServiceCollection services, bool sampleHost)
    {
        AddPanel(services);
#if DEBUG
        if (sampleHost)
        {
            Development.HostStandIns.Add(services);
            return;
        }
#endif
        AddHost(services);
    }

    #endregion

    #region Private methods

    /// <summary>
    /// The services of the panel itself: the configuration of the appliance and its setup, its services, their updates and
    /// those of Lux OS, the storage with its alerts, the remote access, the backups and the statistics
    /// </summary>
    /// <param name="services">The services of the panel</param>
    private static void AddPanel(IServiceCollection services)
    {
        // The clients of the web: GitHub for the releases of Lux and Lux OS, the registries of the images and the
        // downloads of LuxPlayer and of the system bundles
        WebClients clients = new WebClients();
        services.AddSingleton(new GitHubReleases(clients.GitHub));
        services.AddSingleton(new ImageRegistry(clients.Web));
        services.AddSingleton(clients.Web);
        services.AddSingleton<LuxReleases>();

        services.AddSingleton<AppliancePages>();
        services.AddSingleton<ApplianceStore>();
        services.AddSingleton<ApplianceTimeZone>();
        services.AddSingleton<NetworkChanges>();
        services.AddSingleton<ServiceCatalog>();
        if (OperatingSystem.IsLinux())
            services.AddSingleton<IUnitManager, SystemdUnitManager>();
        else
            services.AddSingleton<IUnitManager, UnmanagedUnits>();
        services.AddSingleton<LuxPlayerInstaller>();
        services.AddSingleton<LuxPlayerServer>();
        services.AddSingleton(provider => new LuxSuite(provider.GetRequiredService<ServiceCatalog>().Entries
            .Where(entry => entry.Update == UpdatePolicy.Lux)
            .Select<CatalogEntry, ILuxComponent>(entry => entry.Container is null
                ? provider.GetRequiredService<LuxPlayerInstaller>()
                : new LuxContainerComponent(provider.GetRequiredService<ContainerServices>(), entry))));
        services.AddSingleton<ServiceBoard>();
        services.AddSingleton<ServiceOperations>();
        services.AddSingleton<UpdateCheck>();
        services.AddSingleton<SystemUpdate>();
        services.AddSingleton<BundleUpload>();
        services.AddHostedService(provider => provider.GetRequiredService<BundleUpload>());
        services.AddSingleton<AlertBoard>();
        services.AddSingleton<DiskSpaces>();
        services.AddSingleton<ProcessorTemperature>();
        if (OperatingSystem.IsLinux())
            services.AddSingleton<IHostMetrics, ProcHostMetrics>();
        else
            services.AddSingleton<IHostMetrics, DiskOnlyMetrics>();
        services.AddSingleton<StatsMonitor>();
        services.AddSingleton<DockerHost>();
        services.AddSingleton<ContainerServices>();
        services.AddSingleton<PanelUpdate>();
        services.AddHostedService<ConsoleServiceList>();
        services.AddHostedService<InterruptedUpdates>();
        services.AddHostedService<LuxDspFollower>();
        services.AddSingleton<LuxDspClient>();
        services.AddSingleton<LmsClient>();
        services.AddSingleton<MusicSpaces>();
        services.AddSingleton<MusicLibrary>();
        services.AddSingleton<StorageOverview>();
        services.AddSingleton<IAlertSource>(provider => provider.GetRequiredService<StorageOverview>());
        services.AddSingleton<RemoteAccessService>();
        services.AddSingleton<BackupSelection>();
        services.AddSingleton<BackupService>();
        services.AddHostedService(provider => provider.GetRequiredService<BackupService>());
        services.AddSingleton<BackupRestore>();
        services.AddSingleton<SoundCards>();
        services.AddSingleton<SetupWizard>();
    }

    /// <summary>
    /// The host: its machine, its programs, its network, its name, its slots, its SSH access, its disks, its archives, its
    /// graphics and sound cards and the storage of its backups
    /// </summary>
    /// <param name="services">The services of the panel</param>
    private static void AddHost(IServiceCollection services)
    {
        services.AddSingleton(_ => HostPlatform.Read(HostPlatform.HostRoot, RuntimeInformation.ProcessArchitecture));
        services.AddSingleton<HostShell>();
        services.AddSingleton<SystemBus>();
        services.AddSingleton<INetworkSettings, NetworkManagerSettings>();
        services.AddSingleton<IHostIdentity, SystemdHostIdentity>();
        services.AddSingleton<ISystemImage, RaucSystemImage>();
        services.AddSingleton<ISystemReleases, LuxOsReleases>();
        services.AddSingleton<ISupportAccess, HostSupportAccess>();
        services.AddSingleton<IDiskInventory, LsblkDiskInventory>();
        services.AddSingleton<HostShares>();
        services.AddSingleton<IMusicStorage, HostMusicStorage>();
        services.AddSingleton<IGraphicsCards, SysfsGraphicsCards>();
        services.AddSingleton<ISoundCardHost, HostSoundCard>();
        services.AddSingleton<ZfsArchiveHost>();
        services.AddSingleton<IArchiveHost>(provider => provider.GetRequiredService<ZfsArchiveHost>());
        services.AddSingleton<IDiskHealthReader>(provider => provider.GetRequiredService<ZfsArchiveHost>());
        services.AddHostedService<StorageMaintenance>();
        services.AddSingleton<IRemoteHost, HostRemoteAccess>();
        services.AddSingleton<IBackupStorage, HostBackupStorage>();
    }

    #endregion
}
