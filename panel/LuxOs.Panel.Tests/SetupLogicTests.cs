using System.Net;
using LuxOs.Panel.Catalog;
using LuxOs.Panel.Configuration;
using LuxOs.Panel.Graphics;
using LuxOs.Panel.HostSystem;
using LuxOs.Panel.Network;
using LuxOs.Panel.Setup;
using LuxOs.Panel.Storage;
using Microsoft.Extensions.Options;
using Tmds.DBus.Protocol;

namespace LuxOs.Panel.Tests;

/// <summary>
/// The rules of the first setup: the names, the network, the disks, the archives, the mounts, the graphics cards and the
/// services with their addresses
/// </summary>
public sealed class SetupLogicTests
{
    #region Public methods

    /// <summary>
    /// A name becomes a host name in lower case ASCII with the Lux prefix once, whatever the person typed
    /// </summary>
    [Theory]
    [InlineData("Living room", "lux-living-room")]
    [InlineData("Salotto più bello", "lux-salotto-piu-bello")]
    [InlineData("  Lux-Studio!! ", "lux-studio")]
    [InlineData("ÜBER 2", "lux-uber-2")]
    [InlineData("--", null)]
    [InlineData("", null)]
    public void NameBecomesHostName(string name, string? expected)
    {
        Assert.Equal(expected, ApplianceName.HostName(name));
    }

    /// <summary>
    /// A host name stays within the 63 characters of a DNS label and does not end with a dash
    /// </summary>
    [Fact]
    public void HostNameFitsADnsLabel()
    {
        string hostName = ApplianceName.HostName(new string('a', 58) + " b" + new string('c', 20))!;

        Assert.True(hostName.Length <= 63);
        Assert.False(hostName.EndsWith('-'));
    }

    /// <summary>
    /// A static address takes the gateway inside its network only, and every name server must be an address
    /// </summary>
    [Fact]
    public void StaticAddressingChecksItsParts()
    {
        StaticAddressing parsed = StaticAddressing.Parse("192.168.1.20", 24, "192.168.1.1", "1.1.1.1, 9.9.9.9")!;

        Assert.Equal("192.168.1.20/24", parsed.Address.ToString());
        Assert.Equal([IPAddress.Parse("1.1.1.1"), IPAddress.Parse("9.9.9.9")], parsed.Dns);
        Assert.Null(StaticAddressing.Parse("192.168.1.20", 24, "192.168.2.1", null));
        Assert.Null(StaticAddressing.Parse("192.168.1.20", 24, "192.168.1.20", null));
        Assert.Null(StaticAddressing.Parse("192.168.1", 24, "192.168.1.1", null));
        Assert.Null(StaticAddressing.Parse("192.168.1.20", 33, "192.168.1.1", null));
        Assert.Null(StaticAddressing.Parse("192.168.1.20", 24, "192.168.1.1", "dns.example"));
    }

    /// <summary>
    /// An access point with a pre-shared key is WPA, also when it takes SAE beside it; SAE alone is WPA3; privacy with
    /// no key management named still asks for a password
    /// </summary>
    [Theory]
    [InlineData(0u, 0u, 0u, WifiSecurity.Open)]
    [InlineData(1u, 0x100u, 0u, WifiSecurity.Wpa)]
    [InlineData(1u, 0u, 0x100u, WifiSecurity.Wpa)]
    [InlineData(1u, 0u, 0x500u, WifiSecurity.Wpa)]
    [InlineData(1u, 0u, 0x400u, WifiSecurity.Wpa3)]
    [InlineData(1u, 0u, 0u, WifiSecurity.Wpa)]
    public void AccessPointFlagsGiveTheSecurity(uint flags, uint wpaFlags, uint rsnFlags, WifiSecurity expected)
    {
        Assert.Equal(expected, NetworkManagerSettings.Security(flags, wpaFlags, rsnFlags));
    }

    /// <summary>
    /// A Wi-Fi connection takes the key management of its security, sae for WPA3 alone, and looks for a hidden network
    /// by its name; an open one has no security
    /// </summary>
    [Fact]
    public void WifiConnectionFollowsSecurityAndHiddenName()
    {
        Dictionary<string, Dictionary<string, VariantValue>> wpa3 = NetworkManagerSettings.NewConnection(new NetworkChange("wlp2s0", NetworkKind.WiFi, "Studio", "secret-pass", WifiSecurity.Wpa3, true, null));
        Dictionary<string, Dictionary<string, VariantValue>> wpa = NetworkManagerSettings.NewConnection(new NetworkChange("wlp2s0", NetworkKind.WiFi, "Casa", "secret-pass", WifiSecurity.Wpa, false, null));
        Dictionary<string, Dictionary<string, VariantValue>> open = NetworkManagerSettings.NewConnection(new NetworkChange("wlp2s0", NetworkKind.WiFi, "Ospiti", null, WifiSecurity.Open, false, null));

        Assert.Equal("sae", wpa3["802-11-wireless-security"]["key-mgmt"].GetString());
        Assert.Equal("secret-pass", wpa3["802-11-wireless-security"]["psk"].GetString());
        Assert.True(wpa3["802-11-wireless"]["hidden"].GetBool());
        Assert.Equal("wpa-psk", wpa["802-11-wireless-security"]["key-mgmt"].GetString());
        Assert.False(wpa["802-11-wireless"]["hidden"].GetBool());
        Assert.False(open.ContainsKey("802-11-wireless-security"));
    }

    /// <summary>
    /// A static connection is manual, which leaves out what DHCP offers, and holds the name servers typed alone, as
    /// numbers in the order of the network
    /// </summary>
    [Fact]
    public void StaticConnectionHasOnlyTheNameServersTyped()
    {
        StaticAddressing typed = StaticAddressing.Parse("192.168.1.60", 24, "192.168.1.1", "192.168.1.1, 9.9.9.9")!;

        Dictionary<string, VariantValue> ipv4 = NetworkManagerSettings.NewConnection(new NetworkChange("enp3s0", NetworkKind.Ethernet, null, null, WifiSecurity.Open, false, typed))["ipv4"];

        Assert.Equal("manual", ipv4["method"].GetString());
        Assert.Equal([0x0101A8C0u, 0x09090909u], ipv4["dns"].GetArray<uint>());
    }

    /// <summary>
    /// A card has the names of the hardware database, then those it gives itself; one built into the board has none
    /// </summary>
    [Theory]
    [InlineData("ID_MODEL=802.11ac_NIC\nID_MODEL_FROM_DATABASE=RTL8812AU\nID_VENDOR=Realtek\nID_VENDOR_FROM_DATABASE=Realtek Corp.\n", "Realtek Corp. RTL8812AU")]
    [InlineData("ID_VENDOR=Realtek\nID_MODEL=802.11ac_NIC\n", "Realtek 802.11ac NIC")]
    [InlineData("INTERFACE=wlan0\nDRIVER=brcmfmac\n", null)]
    public void CardModelComesFromUdev(string properties, string? expected)
    {
        Assert.Equal(expected, NetworkManagerSettings.Model(properties));
    }

    /// <summary>
    /// A gateway answers when the ARP table has its address, complete, on the interface of the change
    /// </summary>
    [Fact]
    public void GatewayAnswersOnItsInterface()
    {
        string[] table =
        [
            "IP address       HW type     Flags       HW address            Mask     Device",
            "192.168.1.1      0x1         0x2         aa:bb:cc:dd:ee:ff     *        eth0",
            "192.168.1.9      0x1         0x0         00:00:00:00:00:00     *        eth0",
        ];

        Assert.True(NetworkManagerSettings.Answered(table, "eth0", IPAddress.Parse("192.168.1.1")));
        Assert.False(NetworkManagerSettings.Answered(table, "wlan0", IPAddress.Parse("192.168.1.1")));
        Assert.False(NetworkManagerSettings.Answered(table, "eth0", IPAddress.Parse("192.168.1.9")));
    }

    /// <summary>
    /// The disk list leaves out the system disk, by its data partition or by its root, the swap in RAM and the boot areas
    /// of an eMMC; it keeps the filesystems Lux OS mounts, names a disk by its stable path and tells what else it holds
    /// </summary>
    [Fact]
    public void DiskListingKeepsTheMusicDisks()
    {
        const string json = """
            {"blockdevices":[
              {"name":"nvme0n1","path":"/dev/nvme0n1","type":"disk","size":256060514304,"model":"Samsung SSD 980","vendor":null,"serial":"S1","tran":"nvme","fstype":null,"label":null,"uuid":null,"partlabel":null,"mountpoints":[null],"id-link":"nvme-Samsung_SSD_980_S1",
               "children":[
                 {"name":"nvme0n1p1","path":"/dev/nvme0n1p1","type":"part","size":536870912,"fstype":"vfat","uuid":"AAAA-BBBB","partlabel":"EFI","mountpoints":["/boot/efi"]},
                 {"name":"nvme0n1p3","path":"/dev/nvme0n1p3","type":"part","size":200000000000,"fstype":"ext4","uuid":"u-data","partlabel":"luxdata","mountpoints":["/data"]}]},
              {"name":"sda","path":"/dev/sda","type":"disk","size":2000398934016,"model":"WDC WD20EFRX","vendor":"ATA     ","serial":"WD-1","tran":"sata","fstype":null,"mountpoints":[null],"id-link":"ata-WDC_WD20EFRX_WD-1",
               "children":[
                 {"name":"sda1","path":"/dev/sda1","type":"part","size":2000397000000,"fstype":"ext4","label":"Music","uuid":"u-music","mountpoints":[null]}]},
              {"name":"sdb","path":"/dev/sdb","type":"disk","size":1000204886016,"model":"T7","vendor":"Samsung","serial":"S5","tran":"usb","fstype":null,"mountpoints":[null],
               "children":[
                 {"name":"sdb1","path":"/dev/sdb1","type":"part","size":1000000000000,"fstype":"exfat","label":null,"uuid":"6A3B-1F20","mountpoints":[null]},
                 {"name":"sdb2","path":"/dev/sdb2","type":"part","size":1000000,"fstype":"swap","uuid":"u-swap","mountpoints":[null]}]},
              {"name":"sdc","path":"/dev/sdc","type":"disk","size":4000787030016,"model":"WD40","serial":"WD-4","tran":"sata","fstype":null,"mountpoints":[null],"id-link":"ata-WD40_WD-4",
               "children":[
                 {"name":"sdc1","path":"/dev/sdc1","type":"part","size":4000777030016,"fstype":"zfs_member","label":"attic","uuid":"77","mountpoints":[null]}]},
              {"name":"mmcblk0boot0","path":"/dev/mmcblk0boot0","type":"disk","size":4194304,"mountpoints":[null]},
              {"name":"zram0","path":"/dev/zram0","type":"disk","size":4000000000,"mountpoints":["[SWAP]"]}
            ]}
            """;

        IReadOnlyList<Disk> disks = DiskListing.Parse(json);

        Assert.Equal(["/dev/sda", "/dev/sdb", "/dev/sdc"], disks.Select(disk => disk.Path));
        Disk music = disks[0];
        Assert.Equal("/dev/disk/by-id/ata-WDC_WD20EFRX_WD-1", music.StablePath);
        Assert.Equal("WDC WD20EFRX", music.Model);
        Assert.Equal("Music", Assert.Single(music.Volumes).Label);
        Disk usb = disks[1];
        Assert.True(usb.Usb);
        Assert.Equal("/dev/sdb", usb.StablePath);
        Assert.Equal("exfat", Assert.Single(usb.Volumes).FileSystem);
        Assert.Equal(["WD-4", "attic ZFS"], disks[2].Details);
    }

    /// <summary>
    /// The suggested mode follows the number of disks, and only the modes the disks allow are offered
    /// </summary>
    [Theory]
    [InlineData(1, "single", new[] { "single" })]
    [InlineData(2, "mirror", new[] { "mirror" })]
    [InlineData(3, "raidz1", new[] { "mirror", "raidz1" })]
    [InlineData(4, "raidz2", new[] { "mirror", "raidz1", "raidz2" })]
    [InlineData(6, "raidz2", new[] { "mirror", "raidz1", "raidz2" })]
    public void ArchiveModeFollowsTheDisks(int disks, string suggested, string[] offered)
    {
        Assert.Equal(suggested, ArchiveMode.Suggested(disks).Key);
        Assert.Equal(offered, ArchiveMode.For(disks).Select(mode => mode.Key));
    }

    /// <summary>
    /// The capacity of an archive is the smallest disk times the disks that hold data, and the rest are the disks that
    /// can fail
    /// </summary>
    [Fact]
    public void ArchiveCapacityAndFailures()
    {
        long[] sizes = [4_000, 4_000, 3_000, 4_000];

        Assert.Equal(3_000, ArchiveMode.Mirror.Capacity(sizes));
        Assert.Equal(3, ArchiveMode.Mirror.FailuresTolerated(4));
        Assert.Equal(9_000, ArchiveMode.RaidZ1.Capacity(sizes));
        Assert.Equal(1, ArchiveMode.RaidZ1.FailuresTolerated(4));
        Assert.Equal(6_000, ArchiveMode.RaidZ2.Capacity(sizes));
        Assert.Equal(2, ArchiveMode.RaidZ2.FailuresTolerated(4));
        Assert.Equal(0, ArchiveMode.Single.FailuresTolerated(1));
    }

    /// <summary>
    /// The creation of an archive names its layout before its disks, and a single disk goes without one
    /// </summary>
    [Fact]
    public void ArchiveCreationArguments()
    {
        IReadOnlyList<string> mirror = ArchiveMode.Mirror.CreateArguments("music", ["/dev/disk/by-id/a", "/dev/disk/by-id/b"], "/srv/music/music");
        IReadOnlyList<string> single = ArchiveMode.Single.CreateArguments("music", ["/dev/disk/by-id/a"], "/srv/music/music");

        Assert.Equal(["music", "mirror", "/dev/disk/by-id/a", "/dev/disk/by-id/b"], mirror.Skip(mirror.Count - 4));
        Assert.Contains("mountpoint=/srv/music/music", mirror);
        Assert.Equal(["music", "/dev/disk/by-id/a"], single.Skip(single.Count - 2));
    }

    /// <summary>
    /// The name of a mount unit is the path escaped as systemd escapes it
    /// </summary>
    [Theory]
    [InlineData("/srv/music/Music", "srv-music-Music.mount")]
    [InlineData("/srv/music/nas-Musica", "srv-music-nas\\x2dMusica.mount")]
    [InlineData("/srv/music/.hidden", "srv-music-.hidden.mount")]
    [InlineData("/srv/music/più", "srv-music-pi\\xc3\\xb9.mount")]
    [InlineData("/", "-.mount")]
    public void MountUnitNameEscapesThePath(string where, string expected)
    {
        Assert.Equal(expected, MusicMount.UnitName(where));
    }

    /// <summary>
    /// A mount never holds the boot and gives up after its timeout; a network mount waits for the network
    /// </summary>
    [Fact]
    public void MountUnitDoesNotHoldTheBoot()
    {
        string local = MusicMount.ForVolume(new Volume("/dev/sda1", "ext4", "Music", "u-music", 1), "/srv/music/Music").UnitText("Music");
        NetworkShare export = new NetworkShare(ShareProtocol.Nfs, "nas.local", "/volume1/music", null);
        string share = MusicMount.ForShare(export, null, null, "/srv/music/nas").UnitText("nas");

        Assert.Contains("What=/dev/disk/by-uuid/u-music", local);
        Assert.Contains("Options=nofail,", local);
        Assert.Contains("TimeoutSec=", local);
        Assert.Contains("WantedBy=local-fs.target", local);
        Assert.Contains("What=nas.local:/volume1/music", share);
        Assert.Contains("_netdev", share);
        Assert.Contains("WantedBy=remote-fs.target", share);
    }

    /// <summary>
    /// The music of a share is mounted read only, and the backups read and write, with their files for root only
    /// </summary>
    [Fact]
    public void ShareIsReadOnlyForTheMusic()
    {
        NetworkShare smb = new NetworkShare(ShareProtocol.Smb, "nas", "/music/", null);
        NetworkShare nfs = new NetworkShare(ShareProtocol.Nfs, "nas", "music", null);

        Assert.Equal(
            "//nas/music ro,vers=3.1.1,credentials=/c,iocharset=utf8,_netdev",
            Text(MusicMount.ForShare(smb, "3.1.1", "/c", "/mnt")));
        Assert.Equal(
            "//nas/music vers=2.1,guest,iocharset=utf8,file_mode=0600,dir_mode=0700,_netdev",
            Text(MusicMount.ForShare(smb, "2.1", null, "/mnt", true)));
        Assert.Equal("nas:/music ro,soft,timeo=100,retrans=2,_netdev", Text(MusicMount.ForShare(nfs, null, null, "/mnt")));
        Assert.Equal("nas:/music soft,timeo=100,retrans=2,_netdev", Text(MusicMount.ForShare(nfs, null, null, "/mnt", true)));

        static string Text(MusicMount mount) => $"{mount.What} {string.Join(',', mount.Options)}";
    }

    /// <summary>
    /// A folder name keeps the safe characters of a name and falls back when nothing is left
    /// </summary>
    [Theory]
    [InlineData("My Music", "fallback", "My-Music")]
    [InlineData("nas/Musica", "fallback", "nas-Musica")]
    [InlineData("..", "fallback", "fallback")]
    [InlineData(null, "fallback", "fallback")]
    public void FolderNameIsSafe(string? name, string fallback, string expected)
    {
        Assert.Equal(expected, MusicMount.FolderName(name, fallback));
    }

    /// <summary>
    /// The user of the music share is a Linux user name
    /// </summary>
    [Theory]
    [InlineData("music", true)]
    [InlineData("lux_user-1", true)]
    [InlineData("Music", false)]
    [InlineData("1music", false)]
    [InlineData("", false)]
    public void ShareUserIsALinuxName(string user, bool valid)
    {
        Assert.Equal(valid, SambaConfig.ValidUser(user));
    }

    /// <summary>
    /// The name of a card comes from its maker and the marketing name in brackets
    /// </summary>
    [Theory]
    [InlineData("01:00.0 \"VGA compatible controller\" \"NVIDIA Corporation\" \"GA106 [GeForce RTX 3060 Lite Hash Rate]\" -ra1 \"ASUSTeK\" \"Device 8816\"", "NVIDIA GeForce RTX 3060 Lite Hash Rate")]
    [InlineData("03:00.0 \"VGA compatible controller\" \"Advanced Micro Devices, Inc. [AMD/ATI]\" \"Navi 23 [Radeon RX 6600/6600 XT/6600M]\" -rc1", "AMD Radeon RX 6600/6600 XT/6600M")]
    [InlineData("00:02.0 \"VGA compatible controller\" \"Intel Corporation\" \"AlderLake-S GT1\" -r0c", "Intel AlderLake-S GT1")]
    [InlineData("00:02.0 \"VGA compatible controller\"", null)]
    public void CardNameFromLspci(string line, string? expected)
    {
        Assert.Equal(expected, GraphicsCard.NameFromLspci(line));
    }

    /// <summary>
    /// The graphics of a Raspberry Pi, a render node of a device without a PCI id, is not a card to
    /// choose for LuxDSP
    /// </summary>
    /// <returns>A task that completes with the test</returns>
    [Fact]
    public async Task RaspberryPiHasNoGraphicsCard()
    {
        string devices = Directory.CreateTempSubdirectory("lux-drm-").FullName;
        try
        {
            string node = Directory.CreateDirectory(Path.Combine(devices, "renderD128")).FullName;
            Directory.CreateSymbolicLink(Path.Combine(node, "device"), Directory.CreateDirectory(Path.Combine(devices, "fec00000.v3d")).FullName);

            SysfsGraphicsCards cards = new SysfsGraphicsCards(new HostShell(), Options.Create(new PanelOptions { GraphicsDevices = devices }));

            Assert.Empty(await cards.CardsAsync(CancellationToken.None));
        }
        finally
        {
            Directory.Delete(devices, true);
        }
    }

    /// <summary>
    /// An NVIDIA card goes by its CDI index among the NVIDIA cards in PCI order; an Intel or AMD card by its render node
    /// and its group
    /// </summary>
    [Fact]
    public void GraphicsAssignmentByVendor()
    {
        GraphicsCard intel = new GraphicsCard("0000:00:02.0", GraphicsCard.IntelVendor, 0x4680, "Intel", "/dev/dri/renderD128", null);
        GraphicsCard first = new GraphicsCard("0000:01:00.0", GraphicsCard.NvidiaVendor, 0x2504, "First", "/dev/dri/renderD129", null);
        GraphicsCard second = new GraphicsCard("0000:02:00.0", GraphicsCard.NvidiaVendor, 0x2504, "Second", "/dev/dri/renderD130", null);
        GraphicsCard[] cards = [second, intel, first];

        Assert.Equal("nvidia.com/gpu=1", GraphicsAssignment.For(second, cards, null).CdiDevice);
        Assert.Equal("nvidia.com/gpu=0", GraphicsAssignment.For(first, cards, null).CdiDevice);
        GraphicsAssignment integrated = GraphicsAssignment.For(intel, cards, 993);
        Assert.Equal(("/dev/dri/renderD128", 993), (integrated.RenderNode, integrated.RenderGroup));
        Assert.Null(integrated.CdiDevice);
    }

    /// <summary>
    /// The summary gives the panel on port 80, the web services on their ports, Plex Media Server with the path that claims
    /// it, and Roon Server without an address
    /// </summary>
    [Fact]
    public void ServiceAddresses()
    {
        string root = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        ServiceCatalog catalog = Machines.Catalog(new PanelOptions { DataRoot = root }, Machines.Pc);

        IReadOnlyList<ServiceAddress> roon = ServiceAddress.Of([ServiceId.LuxDsp, ServiceId.Roon], "lux-studio.local", catalog);
        IReadOnlyList<ServiceAddress> lms = ServiceAddress.Of([ServiceId.LuxDsp, ServiceId.Lms], "lux-studio.local", catalog);

        IReadOnlyList<ServiceAddress> plex = ServiceAddress.Of([ServiceId.Plex], "lux-studio.local", catalog);

        Assert.Equal(new ServiceAddress(ServiceId.Panel, "http://lux-studio.local/"), roon[0]);
        Assert.Contains(new ServiceAddress(ServiceId.LuxDsp, "http://lux-studio.local:8790/"), roon);
        Assert.Contains(new ServiceAddress(ServiceId.Roon, null), roon);
        Assert.Contains(new ServiceAddress(ServiceId.Lms, "http://lux-studio.local:9000/"), lms);
        Assert.Contains(new ServiceAddress(ServiceId.Plex, "http://lux-studio.local:32400/web"), plex);
    }

    #endregion
}
