using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using LuxOs.Panel.Catalog;
using LuxOs.Panel.Configuration;
using LuxOs.Panel.Graphics;
using LuxOs.Panel.HostSystem;
using LuxOs.Panel.Network;
using LuxOs.Panel.Releases;
using LuxOs.Panel.Sound;
using LuxOs.Panel.Storage;
using LuxOs.Panel.Support;
using LuxOs.Panel.SystemImage;
using Microsoft.Extensions.Options;

namespace LuxOs.Panel.Development;

/// <summary>
/// Stand-ins of the host for a development run on a system that is not the appliance: a sample host with three network
/// interfaces, four disks, Lux OS in two slots and no SSH access, as a PC with two graphics cards or as a Raspberry Pi 4
/// with a sound card; its changes take a moment and change nothing. A release build does not contain them
/// </summary>
public static class HostStandIns
{
    #region Public methods

    /// <summary>
    /// Registers the stand-ins in place of the host
    /// </summary>
    /// <param name="services">The services of the panel</param>
    public static void Add(IServiceCollection services)
    {
        services.AddSingleton(provider => provider.GetRequiredService<IOptions<PanelOptions>>().Value.SampleRaspberryPi
            ? new HostPlatform("luxos-rpi", Architecture.Arm64, false, true)
            : new HostPlatform("luxos", Architecture.X64, true, false));
        services.AddSingleton<INetworkSettings, SampleNetwork>();
        services.AddSingleton<IHostIdentity, SampleIdentity>();
        services.AddSingleton<ISystemImage, SampleSystemImage>();
        services.AddSingleton<ISystemReleases, SampleSystemReleases>();
        services.AddSingleton<ISupportAccess, UnavailableSupportAccess>();
        services.AddSingleton<IDiskInventory, SampleDisks>();
        services.AddSingleton<IMusicStorage, SampleStorage>();
        services.AddSingleton<IGraphicsCards, SampleGraphics>();
        services.AddSingleton<ISoundCardHost, SampleSoundCard>();
        StorageStandIns.Add(services);
    }

    #endregion

    #region Nested types

    /// <summary>
    /// A cable and the Wi-Fi of the board connected by DHCP, and a USB Wi-Fi card not in use; a change to the password
    /// <c>wrong-password</c> fails
    /// </summary>
    private sealed class SampleNetwork : INetworkSettings
    {
        /// <summary>
        /// The networks in reach
        /// </summary>
        private static readonly WifiNetwork[] s_networks = [new WifiNetwork("Casa", 82, WifiSecurity.Wpa), new WifiNetwork("Casa-5G", 64, WifiSecurity.Wpa3), new WifiNetwork("Ospiti", 41, WifiSecurity.Open)];

        /// <summary>
        /// The Wi-Fi network each connected interface joined
        /// </summary>
        private readonly Dictionary<string, WifiNetwork> _joined = new Dictionary<string, WifiNetwork> { ["wlp2s0"] = s_networks[0] };

        /// <inheritdoc />
        public Task<IReadOnlyList<HostInterface>> InterfacesAsync(CancellationToken cancellation) => Task.FromResult<IReadOnlyList<HostInterface>>(
        [
            new HostInterface("enp3s0", NetworkKind.Ethernet, true, Addressing.Automatic, [new InterfaceAddress(IPAddress.Parse("192.168.1.50"), 24)], IPAddress.Parse("192.168.1.1"), [IPAddress.Parse("192.168.1.1")], null, "Realtek Semiconductor Co., Ltd. RTL8111/8168/8411 PCI Express Gigabit Ethernet Controller"),
            this.Wifi("wlp2s0", "192.168.1.57", null),
            this.Wifi("wlx00c0caa1b2c3", "192.168.1.58", "Realtek Semiconductor Corp. RTL8812AU 802.11a/b/g/n/ac 2T2R DB WLAN Adapter"),
        ]);

        /// <inheritdoc />
        public async Task<IReadOnlyList<WifiNetwork>> ScanAsync(string interfaceName, CancellationToken cancellation)
        {
            await Task.Delay(1500, cancellation);
            return s_networks;
        }

        /// <inheritdoc />
        public async Task<IPAddress> ApplyAsync(NetworkChange change, CancellationToken cancellation)
        {
            await Task.Delay(2000, cancellation);
            if (change.Password == "wrong-password")
                throw new InvalidOperationException("the connection did not come up");
            if (change.Kind == NetworkKind.WiFi)
                this._joined[change.Interface] = s_networks.FirstOrDefault(network => network.Ssid == change.Ssid) ?? new WifiNetwork(change.Ssid!, 70, change.Security);
            return change.Static?.Address.Address ?? IPAddress.Parse("192.168.1.57");
        }

        /// <inheritdoc />
        public Task ForgetWifiAsync(string interfaceName)
        {
            this._joined.Remove(interfaceName);
            return Task.Delay(500);
        }

        /// <summary>
        /// A Wi-Fi interface, connected when it joined a network
        /// </summary>
        /// <param name="name">The interface</param>
        /// <param name="address">Its address when connected</param>
        /// <param name="model">Its maker and model</param>
        /// <returns>The interface</returns>
        private HostInterface Wifi(string name, string address, string? model) => this._joined.TryGetValue(name, out WifiNetwork? joined)
            ? new HostInterface(name, NetworkKind.WiFi, true, Addressing.Automatic, [new InterfaceAddress(IPAddress.Parse(address), 24)], IPAddress.Parse("192.168.1.1"), [IPAddress.Parse("192.168.1.1")], joined, model)
            : new HostInterface(name, NetworkKind.WiFi, false, null, [], null, [], null, model);
    }

    /// <summary>
    /// A name and a time zone that go nowhere
    /// </summary>
    private sealed class SampleIdentity : IHostIdentity
    {
        /// <inheritdoc />
        public Task SetHostNameAsync(string hostName, CancellationToken cancellation) => Task.Delay(500, cancellation);

        /// <inheritdoc />
        public Task SetTimeZoneAsync(string timeZone, CancellationToken cancellation) => Task.Delay(500, cancellation);

        /// <inheritdoc />
        public Task<IReadOnlyList<string>> TimeZonesAsync(CancellationToken cancellation) =>
            Task.FromResult<IReadOnlyList<string>>(["America/New_York", "Asia/Tokyo", "Europe/London", "Europe/Rome", "UTC"]);
    }

    /// <summary>
    /// A disk with music on ext4, two empty disks, a USB disk on exFAT, the disks of two archives and the system disk
    /// </summary>
    private sealed class SampleDisks : IDiskInventory
    {
        /// <summary>
        /// A terabyte, as disks count it
        /// </summary>
        private const long Terabyte = 1_000_000_000_000;

        /// <inheritdoc />
        public async Task<IReadOnlyList<Disk>> DisksAsync(CancellationToken cancellation) =>
            (await this.AllDisksAsync(cancellation)).Where(disk => !disk.System).ToList();

        /// <inheritdoc />
        public Task<IReadOnlyList<Disk>> AllDisksAsync(CancellationToken cancellation) => Task.FromResult<IReadOnlyList<Disk>>(
        [
            new Disk("/dev/nvme0n1", "/dev/disk/by-id/nvme-Samsung_SSD_980_500GB_S64DNX0R", "Samsung SSD 980 500GB", "S64DNX0R", Terabyte / 2, "nvme", [], true),
            new Disk("/dev/sda", "/dev/disk/by-id/ata-WDC_WD20EFRX-68EUZN0_WD-WCC4M1", "WDC WD20EFRX-68EUZN0", "WD-WCC4M1", 2 * Terabyte, "sata", [new Volume("/dev/sda1", "ext4", "Music", "5f1c2a9e-8b0d-4d0e-9a51-0c6f7d2e1a11", 2 * Terabyte)]),
            new Disk("/dev/sdb", "/dev/disk/by-id/ata-WDC_WD40EFPX-68C6CN0_WD-WX12", "WDC WD40EFPX-68C6CN0", "WD-WX12", 4 * Terabyte, "sata", []),
            new Disk("/dev/sdc", "/dev/disk/by-id/ata-WDC_WD40EFPX-68C6CN0_WD-WX34", "WDC WD40EFPX-68C6CN0", "WD-WX34", 4 * Terabyte, "sata", []),
            new Disk("/dev/sdd", "/dev/disk/by-id/usb-Samsung_Portable_SSD_T7_S5SX", "Samsung Portable SSD T7", "S5SX", 1 * Terabyte, "usb", [new Volume("/dev/sdd1", "exfat", "Archivio", "6A3B-1F20", 1 * Terabyte)]),
            .. StorageStandIns.ArchiveDisks,
        ]);
    }

    /// <summary>
    /// Storage that takes a moment and changes nothing; every share answers on SMB 3.1.1
    /// </summary>
    private sealed class SampleStorage : IMusicStorage
    {
        /// <inheritdoc />
        public Task MountAsync(MusicMount mount, ShareCredentials? credentials, CancellationToken cancellation) => Task.Delay(1000, cancellation);

        /// <inheritdoc />
        public Task CreateArchiveAsync(string name, ArchiveMode mode, IReadOnlyList<Disk> disks, CancellationToken cancellation) => Task.Delay(2000, cancellation);

        /// <inheritdoc />
        public async Task<ShareTest> TestShareAsync(NetworkShare share, CancellationToken cancellation)
        {
            await Task.Delay(1500, cancellation);
            return new ShareTest(true, share.Protocol == ShareProtocol.Smb ? "3.1.1" : null, null);
        }

        /// <inheritdoc />
        public Task ShareMusicAsync(ShareCredentials credentials, CancellationToken cancellation) => Task.Delay(1000, cancellation);

        /// <inheritdoc />
        public Task ResumeSharingAsync(string user, CancellationToken cancellation) => Task.Delay(1000, cancellation);

        /// <inheritdoc />
        public Task StopSharingAsync(CancellationToken cancellation) => Task.Delay(500, cancellation);

        /// <inheritdoc />
        public Task<ShareCredentials?> CredentialsAsync(string unit, CancellationToken cancellation) => Task.FromResult<ShareCredentials?>(null);

        /// <inheritdoc />
        public Task UnmountAsync(string unit, CancellationToken cancellation) => Task.Delay(500, cancellation);
    }

    /// <summary>
    /// The graphics of an Intel processor and an NVIDIA card on a PC, no card on a Raspberry Pi
    /// </summary>
    /// <param name="platform">The machine of the appliance</param>
    private sealed class SampleGraphics(HostPlatform platform) : IGraphicsCards
    {
        /// <inheritdoc />
        public Task<IReadOnlyList<GraphicsCard>> CardsAsync(CancellationToken cancellation) => Task.FromResult<IReadOnlyList<GraphicsCard>>(platform.Architecture == Architecture.Arm64 ? [] :
        [
            new GraphicsCard("0000:00:02.0", GraphicsCard.IntelVendor, 0x4680, "Intel AlderLake-S GT1", "/dev/dri/renderD128", null),
            new GraphicsCard("0000:01:00.0", GraphicsCard.NvidiaVendor, 0x2504, "NVIDIA GeForce RTX 3060", "/dev/dri/renderD129", null),
        ]);

        /// <inheritdoc />
        public Task<int> RenderGroupAsync(GraphicsCard card, CancellationToken cancellation) => Task.FromResult(993);
    }

    /// <summary>
    /// A Raspberry Pi 4 with a HiFiBerry Digi2 Pro, whose EEPROM is read while no card is set
    /// </summary>
    private sealed class SampleSoundCard : ISoundCardHost
    {
        /// <summary>
        /// The lines set
        /// </summary>
        private string _lines = string.Empty;

        /// <inheritdoc />
        public SoundBoard Board() =>
            this._lines.Length == 0 ? new SoundBoard(BoardModel.Pi4, "HiFiBerry", "Digi2 Pro") : new SoundBoard(BoardModel.Pi4, null, null);

        /// <inheritdoc />
        public Task<string> LinesAsync(CancellationToken cancellation) => Task.FromResult(this._lines);

        /// <inheritdoc />
        public Task SetLinesAsync(string lines, CancellationToken cancellation)
        {
            this._lines = lines;
            return Task.Delay(500, cancellation);
        }
    }

    /// <summary>
    /// Lux OS 0.3.0 from slot A, with slot B good; a file that starts as a squashfs, as a bundle does, is a bundle of
    /// Lux OS of the version written on the rest of its first line, or 0.4.0, any other is refused as RAUC refuses it; an installation reports the steps of RAUC over a few
    /// seconds, after which the next boot starts slot B
    /// </summary>
    /// <param name="platform">The machine of the appliance</param>
    private sealed class SampleSystemImage(HostPlatform platform) : ISystemImage
    {
        /// <summary>
        /// The compatible string of the system and of its bundles
        /// </summary>
        private readonly string _compatible = platform.Architecture == Architecture.Arm64 ? "luxos-rpi-arm64" : "luxos-x86-64";

        /// <summary>
        /// The steps of an installation, as <c>rauc install</c> prints them
        /// </summary>
        private static readonly string[] s_steps =
        [
            "installing", "  0% Installing", "  0% Determining slot states", " 20% Determining slot states done.",
            " 20% Checking bundle", " 20% Verifying signature", " 40% Verifying signature done.", " 40% Checking bundle done.",
            " 40% Checking manifest contents", " 60% Checking manifest contents done.", " 60% Determining target install group",
            " 80% Determining target install group done.", " 80% Updating slots", " 80% Checking slot system.1",
            " 85% Checking slot system.1 done.", " 85% Copying image to system.1", " 99% Copying image to system.1 done.",
            " 99% Updating slots done.", "100% Installing done.", "idle",
        ];

        /// <summary>
        /// Whether slot B holds a new system
        /// </summary>
        private bool _installed;

        /// <inheritdoc />
        public Task<SemanticVersion?> InstalledVersionAsync(CancellationToken cancellation) =>
            Task.FromResult(OsRelease.ImageVersion("IMAGE_VERSION=0.3.0"));

        /// <inheritdoc />
        public Task<SlotOverview> SlotsAsync(CancellationToken cancellation) => Task.FromResult(SlotOverview.Parse(
            $$$"""
            {"compatible":"{{{this._compatible}}}","variant":null,"system_version":null,"booted":"A","boot_primary":"{{{(this._installed ? "system.1" : "system.0")}}}","slots":[{"system.1":{"class":"system","device":"/dev/disk/by-partuuid/b","type":"raw","bootname":"B","state":"inactive","parent":null,"mountpoint":null,"boot_status":"good"}},{"system.0":{"class":"system","device":"/dev/disk/by-partuuid/a","type":"raw","bootname":"A","state":"booted","parent":null,"mountpoint":null,"boot_status":"good"}}]}
            """));

        /// <inheritdoc />
        public async Task<BundleInfo> InspectAsync(string bundle, CancellationToken cancellation)
        {
            await Task.Delay(1500, cancellation);
            byte[] head = new byte[32];
            int read;
            await using (FileStream file = File.OpenRead(bundle))
                read = await file.ReadAtLeastAsync(head, head.Length, false, cancellation);
            if (!head.AsSpan().StartsWith("hsqs"u8))
                throw new HostCommandException("rauc", 1, "Reading bundle: " + bundle + "\nInvalid bundle format: Signature size is 0");
            string version = Encoding.ASCII.GetString(head, 4, read - 4).Split('\n')[0].Trim('\0', ' ');
            return new BundleInfo(this._compatible, SemanticVersion.TryParse(version, out _) ? version : "0.4.0");
        }

        /// <inheritdoc />
        public async Task InstallAsync(string bundle, Action<int> progress, CancellationToken cancellation)
        {
            foreach (string line in s_steps)
            {
                await Task.Delay(400, cancellation);
                if (RaucInstallOutput.TryProgress(line, out int percent))
                    progress(percent);
            }
            this._installed = true;
        }

        /// <inheritdoc />
        public Task RebootAsync(CancellationToken cancellation) => Task.Delay(500, cancellation);

        /// <inheritdoc />
        public Task ShutDownAsync(CancellationToken cancellation) => Task.Delay(500, cancellation);
    }

    /// <summary>
    /// The latest release of LuxPlayer in place of one of Lux OS, with the LuxPlayer archive of this system as its bundle:
    /// a real download, resumable and checked against real checksums
    /// </summary>
    /// <param name="lux">The releases of Lux</param>
    /// <param name="platform">The machine of the appliance, with its LuxPlayer archive</param>
    private sealed class SampleSystemReleases(LuxReleases lux, HostPlatform platform) : ISystemReleases
    {
        /// <inheritdoc />
        public async Task<SystemRelease?> LatestAsync(CancellationToken cancellation) =>
            await lux.LatestAsync(cancellation) is { PlayerArchive: Uri archive, PlayerChecksums: Uri checksums } release && release.VersionOf(ServiceId.LuxPlayer) is SemanticVersion version
                ? new SystemRelease(version, platform.LuxPlayerArchive, archive, checksums)
                : null;
    }

    #endregion
}
