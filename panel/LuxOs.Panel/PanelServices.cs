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
/// The services of the panel: those of every appliance, then those of what it runs, LuxPlayer alone or the containers with
/// their music
/// </summary>
public static class PanelServices
{
    #region Public methods

    /// <summary>
    /// Registers the services
    /// </summary>
    /// <param name="services">The services of the panel</param>
    /// <param name="playerOnly">Whether the appliance runs LuxPlayer alone</param>
    /// <param name="sampleHost">Whether a sample host takes the place of the one the panel runs on, which a release build does not contain</param>
    public static void Add(IServiceCollection services, bool playerOnly, bool sampleHost)
    {
        AddCommon(services);
        if (playerOnly)
            AddPlayerOnly(services);
        else
            AddContainersAndMusic(services);
#if DEBUG
        if (sampleHost)
        {
            Development.HostStandIns.Add(services, playerOnly);
            return;
        }
#endif
        AddHost(services);
        if (playerOnly)
            services.AddSingleton<ISoundCardHost, HostSoundCard>();
        else
            AddContainersAndMusicHost(services);
    }

    #endregion

    #region Private methods

    /// <summary>
    /// The services of every appliance: its configuration, LuxPlayer, the updates, the alerts, the statistics and Lux OS
    /// </summary>
    /// <param name="services">The services of the panel</param>
    private static void AddCommon(IServiceCollection services)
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
        services.AddSingleton<ILuxComponent>(provider => provider.GetRequiredService<LuxPlayerInstaller>());
        services.AddSingleton<LuxPlayerServer>();
        services.AddSingleton<LuxSuite>();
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
    }

    /// <summary>
    /// What an appliance with LuxPlayer alone has: the sound card of its board
    /// </summary>
    /// <param name="services">The services of the panel</param>
    private static void AddPlayerOnly(IServiceCollection services)
    {
        services.AddSingleton<SoundCards>();
        services.AddSingleton<SetupWizard, PlayerSetup>();
    }

    /// <summary>
    /// What an appliance with containers has: the services in Docker, the storage with its alerts, the remote access, the
    /// backups on their schedule and their restore
    /// </summary>
    /// <param name="services">The services of the panel</param>
    private static void AddContainersAndMusic(IServiceCollection services)
    {
        services.AddSingleton<DockerHost>();
        services.AddSingleton<ContainerServices>();
        services.AddSingleton<PanelUpdate>();
        services.AddSingleton<ILuxComponent, LuxDspComponent>();
        services.AddHostedService<ConsoleServiceList>();
        services.AddHostedService<InterruptedUpdates>();
        services.AddSingleton<LuxDspClient>();
        services.AddSingleton<LmsClient>();
        services.AddSingleton<MusicSpaces>();
        services.AddSingleton<MusicLibrary>();
        services.AddSingleton<StorageOverview>();
        services.AddSingleton<IAlertSource>(provider => provider.GetRequiredService<StorageOverview>());
        services.AddSingleton<RemoteAccessService>();
        services.AddSingleton<BackupService>();
        services.AddHostedService(provider => provider.GetRequiredService<BackupService>());
        services.AddSingleton<BackupRestore>();
        services.AddSingleton<FullSetup>();
        services.AddSingleton<SetupWizard>(provider => provider.GetRequiredService<FullSetup>());
    }

    /// <summary>
    /// The host of every appliance: its machine, its programs, its network, its name, its slots and its SSH access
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
    }

    /// <summary>
    /// The host of an appliance with containers: its disks, its archives, its graphics cards and the storage of its backups
    /// </summary>
    /// <param name="services">The services of the panel</param>
    private static void AddContainersAndMusicHost(IServiceCollection services)
    {
        services.AddSingleton<IDiskInventory, LsblkDiskInventory>();
        services.AddSingleton<IMusicStorage, HostMusicStorage>();
        services.AddSingleton<IGraphicsCards, SysfsGraphicsCards>();
        services.AddSingleton<ZfsArchiveHost>();
        services.AddSingleton<IArchiveHost>(provider => provider.GetRequiredService<ZfsArchiveHost>());
        services.AddSingleton<IDiskHealthReader>(provider => provider.GetRequiredService<ZfsArchiveHost>());
        services.AddHostedService<StorageMaintenance>();
        services.AddSingleton<IRemoteHost, HostRemoteAccess>();
        services.AddSingleton<IBackupStorage, HostBackupStorage>();
    }

    #endregion
}
