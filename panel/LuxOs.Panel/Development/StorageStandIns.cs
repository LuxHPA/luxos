using LuxOs.Panel.Backup;
using LuxOs.Panel.Configuration;
using LuxOs.Panel.HostSystem;
using LuxOs.Panel.Player;
using LuxOs.Panel.RemoteAccess;
using LuxOs.Panel.Storage;
using Microsoft.Extensions.Options;

namespace LuxOs.Panel.Development;

/// <summary>
/// Stand-ins of the storage, the remote access and the backups of the host for a development run: a RAIDZ1 archive
/// that lost a disk and a mirror where the host has ZFS, whose replacements and additions rebuild over ten minutes;
/// disks with their SMART data; DNS providers; and the backups in a folder next to the data of the run
/// </summary>
public static class StorageStandIns
{
    #region Constants

    /// <summary>
    /// A terabyte, as disks count it
    /// </summary>
    private const long Terabyte = 1_000_000_000_000;

    #endregion

    #region Public methods

    /// <summary>
    /// Registers the stand-ins in place of the host
    /// </summary>
    /// <param name="services">The services of the panel</param>
    public static void Add(IServiceCollection services)
    {
        services.AddSingleton<SampleArchives>();
        services.AddSingleton<IArchiveHost>(provider => provider.GetRequiredService<SampleArchives>());
        services.AddSingleton<IDiskHealthReader>(provider => provider.GetRequiredService<SampleArchives>());
        services.AddSingleton<IRemoteHost, SampleRemote>();
        services.AddSingleton<IBackupStorage, FolderBackupStorage>();
    }

    #endregion

    #region Properties

    /// <summary>
    /// The disks of the two archives
    /// </summary>
    public static IReadOnlyList<Disk> ArchiveDisks { get; } =
    [
        new Disk("/dev/sde", "/dev/disk/by-id/ata-WDC_WD40EFPX-68C6CN0_WD-WX61", "WDC WD40EFPX-68C6CN0", "WD-WX61", 4 * Terabyte, "sata", []),
        new Disk("/dev/sdf", "/dev/disk/by-id/ata-WDC_WD40EFPX-68C6CN0_WD-WX62", "WDC WD40EFPX-68C6CN0", "WD-WX62", 4 * Terabyte, "sata", []),
        new Disk("/dev/sdg", "/dev/disk/by-id/ata-ST2000VN004-2E4164_Z52A1", "ST2000VN004-2E4164", "Z52A1", 2 * Terabyte, "sata", []),
        new Disk("/dev/sdh", "/dev/disk/by-id/ata-ST2000VN004-2E4164_Z52A2", "ST2000VN004-2E4164", "Z52A2", 2 * Terabyte, "sata", []),
    ];

    #endregion

    #region Nested types

    /// <summary>
    /// The archives <c>music</c>, a RAIDZ1 group of three disks with one gone, and <c>vault</c>, a mirror of two disks,
    /// with the SMART data of every disk; a host without ZFS has the disks alone
    /// </summary>
    /// <param name="platform">The machine of the appliance</param>
    private sealed class SampleArchives(HostPlatform platform) : IArchiveHost, IDiskHealthReader
    {
        /// <summary>
        /// How long a rebuild or an expansion takes
        /// </summary>
        private static readonly TimeSpan s_duration = TimeSpan.FromMinutes(10);

        /// <summary>
        /// The disk of the RAIDZ1 group that is gone
        /// </summary>
        private static readonly ArchiveMember s_gone = new ArchiveMember("1734908234098234098", "1734908234098234098", "/dev/disk/by-id/ata-WDC_WD40EFPX-68C6CN0_WD-WX63-part1", "UNAVAIL", 4 * Terabyte, 0, false);

        /// <summary>
        /// The replacement of the gone disk, once started
        /// </summary>
        private (string Disk, DateTimeOffset Start)? _replacement;

        /// <summary>
        /// The disk added to each archive, once started
        /// </summary>
        private readonly Dictionary<string, (string Disk, DateTimeOffset Start)> _additions = [];

        /// <inheritdoc />
        public Task<IReadOnlyList<Archive>> ArchivesAsync(CancellationToken cancellation) =>
            Task.FromResult<IReadOnlyList<Archive>>(platform.Zfs ? [this.Music(), this.Vault()] : []);

        /// <inheritdoc />
        public Task<(long Used, long Available)> SpaceAsync(string name, CancellationToken cancellation) =>
            Task.FromResult(name == "music" ? (5_100_000_000_000L, 2_050_000_000_000L) : (1_240_000_000_000L, 690_000_000_000L));

        /// <inheritdoc />
        public async Task ReplaceAsync(string name, string member, string disk, CancellationToken cancellation)
        {
            await Task.Delay(1500, cancellation);
            this._replacement = (disk, DateTimeOffset.UtcNow);
        }

        /// <inheritdoc />
        public Task ScrubAsync(string name, CancellationToken cancellation) => Task.Delay(500, cancellation);

        /// <inheritdoc />
        public async Task AttachAsync(string name, string target, string disk, CancellationToken cancellation)
        {
            await Task.Delay(1500, cancellation);
            this._additions[name] = (disk, DateTimeOffset.UtcNow);
        }

        /// <inheritdoc />
        public Task<IReadOnlyList<string>> ImportableAsync(CancellationToken cancellation) => Task.FromResult<IReadOnlyList<string>>([]);

        /// <inheritdoc />
        public Task ImportAsync(string name, CancellationToken cancellation) => Task.Delay(1000, cancellation);

        /// <inheritdoc />
        public Task ExportAsync(string name, CancellationToken cancellation) => Task.Delay(1000, cancellation);

        /// <inheritdoc />
        public Task<DiskHealth> ReadAsync(string device, CancellationToken cancellation) => Task.FromResult(device switch
        {
            "/dev/nvme0n1" => new DiskHealth(true, true, 44, 82, null, 3, 6120, new SelfTest("Short", true, "Completed without error", 6100), false),
            "/dev/sda" => new DiskHealth(true, false, 36, 60, 0, null, 31200, new SelfTest("Short offline", true, "Completed without error", 31190), false),
            "/dev/sdb" or "/dev/sdc" => new DiskHealth(true, false, 33, 60, 0, null, 12, null, false),
            "/dev/sde" => new DiskHealth(true, false, 41, 60, 0, null, 18400, new SelfTest("Extended offline", true, "Completed without error", 18300), false),
            "/dev/sdf" => new DiskHealth(true, false, 43, 60, 8, null, 18390, new SelfTest("Extended offline", true, "Completed without error", 18300), false),
            "/dev/sdg" => new DiskHealth(true, false, 47, 60, 0, null, 9020, new SelfTest("Short offline", true, "Completed without error", 9010), false),
            "/dev/sdh" => new DiskHealth(false, false, 63, 60, 112, null, 9015, new SelfTest("Short offline", false, "Completed: read failure", 9010), false),
            _ => new DiskHealth(null, false, null, 60, null, null, null, null, true),
        });

        /// <summary>
        /// The RAIDZ1 archive, degraded until its gone disk is replaced, then rebuilding, then protected
        /// </summary>
        /// <returns>The archive</returns>
        private Archive Music()
        {
            DateTimeOffset now = DateTimeOffset.UtcNow;
            ArchiveMember first = Online("ata-WDC_WD40EFPX-68C6CN0_WD-WX61", "4021", 4);
            ArchiveMember second = Online("ata-WDC_WD40EFPX-68C6CN0_WD-WX62", "4022", 4);
            ArchiveScan scrub = new ArchiveScan(ArchiveScan.Scrub, ArchiveScan.Finished, now.AddDays(-12), now.AddDays(-12).AddHours(7), 5_100_000_000_000, 0, 5_100_000_000_000, 0, 0, null, 0, 0);
            if (this._replacement is not (string disk, DateTimeOffset start))
                return new Archive("music", "9001", "DEGRADED", [new ArchiveGroup("raidz1-0", "raidz", "DEGRADED", [first, second, s_gone])], scrub, null, 0, 6_900_000_000_000, 12 * Terabyte);

            ArchiveMember added = Online(disk["/dev/disk/by-id/".Length..], "4024", 4);
            double done = Math.Min((now - start) / s_duration, 1);
            if (done >= 1)
            {
                ArchiveScan finished = new ArchiveScan(ArchiveScan.Resilver, ArchiveScan.Finished, start, start + s_duration, 3_400_000_000_000, 0, 3_400_000_000_000, 0, 0, start, 3_400_000_000_000, 0);
                return new Archive("music", "9001", Archive.Online, [new ArchiveGroup("raidz1-0", "raidz", Archive.Online, [first, second, added])], finished, null, 0, 6_900_000_000_000, 12 * Terabyte);
            }
            long issued = (long)(3_400_000_000_000 * done);
            ArchiveScan resilver = new ArchiveScan(ArchiveScan.Resilver, ArchiveScan.Scanning, start, null, 3_400_000_000_000, 0, issued, 0, 0, start, issued, 0);
            return new Archive("music", "9001", "DEGRADED", [new ArchiveGroup("raidz1-0", "raidz", "DEGRADED", [first, second, s_gone with { Replacing = true }, added with { Replacing = true }])], resilver, null, 0, 6_900_000_000_000, 12 * Terabyte);
        }

        /// <summary>
        /// The mirror archive, which takes a third disk when asked
        /// </summary>
        /// <returns>The archive</returns>
        private Archive Vault()
        {
            DateTimeOffset now = DateTimeOffset.UtcNow;
            List<ArchiveMember> members = [Online("ata-ST2000VN004-2E4164_Z52A1", "5011", 2), Online("ata-ST2000VN004-2E4164_Z52A2", "5012", 2)];
            ArchiveScan scan = new ArchiveScan(ArchiveScan.Scrub, ArchiveScan.Finished, now.AddDays(-20), now.AddDays(-20).AddHours(3), 1_240_000_000_000, 0, 1_240_000_000_000, 0, 0, null, 0, 0);
            if (this._additions.TryGetValue("vault", out (string Disk, DateTimeOffset Start) addition))
            {
                double done = Math.Min((now - addition.Start) / s_duration, 1);
                long issued = (long)(1_240_000_000_000 * done);
                members.Add(Online(addition.Disk["/dev/disk/by-id/".Length..], "5013", 4));
                scan = new ArchiveScan(ArchiveScan.Resilver, done >= 1 ? ArchiveScan.Finished : ArchiveScan.Scanning, addition.Start, done >= 1 ? addition.Start + s_duration : null, 1_240_000_000_000, 0, issued, 0, 0, addition.Start, issued, 0);
            }
            return new Archive("vault", "9002", Archive.Online, [new ArchiveGroup("mirror-0", "mirror", Archive.Online, members)], scan, null, 0, 1_240_000_000_000, 2 * Terabyte);
        }

        /// <summary>
        /// A disk of an archive that works
        /// </summary>
        /// <param name="id">Its identifier under <c>/dev/disk/by-id</c></param>
        /// <param name="guid">Its identifier in the pool</param>
        /// <param name="terabytes">Its size</param>
        /// <returns>The disk</returns>
        private static ArchiveMember Online(string id, string guid, long terabytes) =>
            new ArchiveMember(id, guid, $"/dev/disk/by-id/{id}-part1", Archive.Online, terabytes * Terabyte, 0, false);
    }

    /// <summary>
    /// ddclient and acme.sh that take a moment and change nothing, with three DNS providers of acme.sh
    /// </summary>
    private sealed class SampleRemote : IRemoteHost
    {
        /// <summary>
        /// Whether ddclient runs
        /// </summary>
        private bool _running;

        /// <inheritdoc />
        public async Task StartDdnsAsync(string configuration, CancellationToken cancellation)
        {
            await Task.Delay(800, cancellation);
            this._running = true;
        }

        /// <inheritdoc />
        public async Task StopDdnsAsync(CancellationToken cancellation)
        {
            await Task.Delay(500, cancellation);
            this._running = false;
        }

        /// <inheritdoc />
        public Task<UnitState> DdnsStateAsync() => Task.FromResult(this._running ? UnitState.Active : UnitState.Inactive);

        /// <inheritdoc />
        public Task<IReadOnlyList<AcmeDnsProvider>> DnsProvidersAsync(CancellationToken cancellation) => Task.FromResult<IReadOnlyList<AcmeDnsProvider>>(
        [
            new AcmeDnsProvider("dns_cf", "Cloudflare", [[new AcmeVariable("CF_Key", "API Key", false), new AcmeVariable("CF_Email", "Your account email", false)], [new AcmeVariable("CF_Token", "API Token", false), new AcmeVariable("CF_Account_ID", "Account ID", false), new AcmeVariable("CF_Zone_ID", "Zone ID. Optional.", true)]]),
            new AcmeDnsProvider("dns_duckdns", "DuckDNS.org", [[new AcmeVariable("DuckDNS_Token", "API Token", false)]]),
            new AcmeDnsProvider("dns_ovh", "OVH.com", [[new AcmeVariable("OVH_END_POINT", "Endpoint", false), new AcmeVariable("OVH_AK", "Application Key", false), new AcmeVariable("OVH_AS", "Application Secret", false), new AcmeVariable("OVH_CK", "Consumer Key", false)]]),
        ]);

        /// <inheritdoc />
        public Task CertifyAsync(CertificateRequest request, CancellationToken cancellation) => Task.Delay(2500, cancellation);
    }

    /// <summary>
    /// Every destination of the backups as one folder next to the data of the run
    /// </summary>
    /// <param name="options">The settings of the panel</param>
    private sealed class FolderBackupStorage(IOptions<PanelOptions> options) : IBackupStorage
    {
        /// <inheritdoc />
        public Task<IBackupFolder> OpenAsync(BackupDestination destination, CancellationToken cancellation)
        {
            string folder = Path.Combine(Path.GetDirectoryName(options.Value.DataRoot.TrimEnd(Path.DirectorySeparatorChar))!, "backups");
            Directory.CreateDirectory(folder);
            return Task.FromResult<IBackupFolder>(new LocalFolder(folder));
        }
    }

    /// <summary>
    /// A folder of backups of the local file system
    /// </summary>
    /// <param name="folder">The folder</param>
    private sealed class LocalFolder(string folder) : IBackupFolder
    {
        /// <inheritdoc />
        public Task<IReadOnlyList<BackupFile>> ListAsync(CancellationToken cancellation) => Task.FromResult<IReadOnlyList<BackupFile>>(
            new DirectoryInfo(folder).EnumerateFiles()
                .Select(file => BackupFile.Parse(file.Name, file.Length))
                .OfType<BackupFile>()
                .OrderByDescending(file => file.Created)
                .ToList());

        /// <inheritdoc />
        public Stream OpenRead(string fileName) => File.OpenRead(Path.Combine(folder, fileName));

        /// <inheritdoc />
        public Stream OpenWrite(string fileName) => File.Create(Path.Combine(folder, fileName));

        /// <inheritdoc />
        public Task RenameAsync(string fileName, string newName, CancellationToken cancellation)
        {
            File.Move(Path.Combine(folder, fileName), Path.Combine(folder, newName), true);
            return Task.CompletedTask;
        }

        /// <inheritdoc />
        public Task DeleteAsync(string fileName, CancellationToken cancellation)
        {
            File.Delete(Path.Combine(folder, fileName));
            return Task.CompletedTask;
        }

        /// <inheritdoc />
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    #endregion
}
