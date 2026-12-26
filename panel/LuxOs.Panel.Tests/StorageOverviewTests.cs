using System.Runtime.InteropServices;
using LuxOs.Panel.Alerts;
using LuxOs.Panel.Configuration;
using LuxOs.Panel.HostSystem;
using LuxOs.Panel.Setup;
using LuxOs.Panel.Storage;
using Microsoft.Extensions.Options;

namespace LuxOs.Panel.Tests;

/// <summary>
/// What the overview of the storage keeps of an archive beyond what its pool tells, and what it reads without archives
/// </summary>
public sealed class StorageOverviewTests : IDisposable
{
    #region Static fields

    /// <summary>
    /// An archive on the disk of the host
    /// </summary>
    private static readonly Archive s_vault = new Archive(
        "vault",
        "9002",
        Archive.Online,
        [new ArchiveGroup("ata-a", "disk", Archive.Online, [new ArchiveMember("a", "1", "/dev/disk/by-id/ata-a-part1", Archive.Online, 4, 0, false)])],
        null,
        null,
        0,
        4,
        8);

    #endregion

    #region Fields

    /// <summary>
    /// A folder of the test, deleted at its end
    /// </summary>
    private readonly string _folder = Directory.CreateTempSubdirectory("lux-storage-test-").FullName;

    #endregion

    #region Public methods

    /// <inheritdoc />
    public void Dispose()
    {
        Directory.Delete(this._folder, true);
    }

    /// <summary>
    /// The last check of an archive stays known after a rebuild took its place in the pool, also to a panel started
    /// again, and a disk the host no longer has is missing from the archive
    /// </summary>
    [Fact]
    public async Task LastCheckOutlivesARebuild()
    {
        DateTimeOffset end = new DateTimeOffset(2026, 12, 1, 7, 0, 0, TimeSpan.Zero);
        ArchiveScan check = new ArchiveScan(ArchiveScan.Scrub, ArchiveScan.Finished, end.AddHours(-4), end, 10, 0, 10, 0, 0, null, 0, 0);
        ArchiveScan rebuild = check with { Function = ArchiveScan.Resilver, End = end.AddDays(3) };
        ArchiveMember works = new ArchiveMember("a", "1", "/dev/disk/by-id/ata-a-part1", Archive.Online, 4, 0, false);
        ArchiveMember gone = new ArchiveMember("b", "2", "/dev/disk/by-id/ata-b-part1", "REMOVED", 4, 0, false);
        Archive archive = new Archive("vault", "9002", "DEGRADED", [new ArchiveGroup("mirror-0", "mirror", "DEGRADED", [works, gone])], check, null, 0, 4, 8);

        StorageSnapshot before = await (await this.OverviewAsync(archive)).ReadAsync(true, CancellationToken.None);
        StorageSnapshot after = await (await this.OverviewAsync(archive with { Scan = rebuild })).ReadAsync(true, CancellationToken.None);

        Assert.Equal(check, Assert.Single(before.Archives).LastCheck);
        Assert.Equal(check, Assert.Single(after.Archives).LastCheck);
        Assert.Equal(gone, Assert.Single(after.Missing).Member);
    }

    /// <summary>
    /// A page that stops while it reads the storage leaves the reading to the others
    /// </summary>
    [Fact]
    public async Task AFrozenPageHoldsNoReading()
    {
        StorageOverview overview = await this.OverviewAsync(s_vault);

        FrozenPage.Run(() => _ = overview.ReadAsync(true, CancellationToken.None));
        StorageSnapshot snapshot = await overview.ReadAsync(true, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Single(snapshot.Disks);
    }

    /// <summary>
    /// An archive of the music the host could not open is told apart from the one that works, and is an alert
    /// </summary>
    [Fact]
    public async Task UnopenedArchiveIsAnAlert()
    {
        StorageOverview overview = await this.OverviewAsync(s_vault, "vault", "attic");

        StorageSnapshot snapshot = await overview.ReadAsync(true, CancellationToken.None);
        IReadOnlyList<Alert> alerts = await ((IAlertSource)overview).ReadAsync(CancellationToken.None);

        Assert.Equal(["attic"], snapshot.Unopened);
        Assert.Contains(alerts, alert => alert.Code == AlertCode.ArchiveFaulted && alert.Values.SequenceEqual(["attic"]));
    }

    /// <summary>
    /// A host without ZFS has its disks with their health, and no archives
    /// </summary>
    [Fact]
    public async Task DisksAreReadWithoutZfs()
    {
        ZfsArchiveHost archives = new ZfsArchiveHost(new HostShell(), Options.Create(new PanelOptions()), new HostPlatform("luxos-rpi", Architecture.Arm64, false, true));
        StorageOverview overview = await this.OverviewAsync(archives, new OneArchive(s_vault), []);

        StorageSnapshot snapshot = await overview.ReadAsync(true, CancellationToken.None);

        Assert.Empty(snapshot.Archives);
        Assert.Empty(await archives.ImportableAsync(CancellationToken.None));
        Assert.NotNull(Assert.Single(snapshot.Disks).Health);
    }

    #endregion

    #region Private methods

    /// <summary>
    /// The overview of a panel just started on a host with an archive
    /// </summary>
    /// <param name="archive">The archive</param>
    /// <param name="used">The names of the archives its music is on</param>
    /// <returns>The overview</returns>
    private Task<StorageOverview> OverviewAsync(Archive archive, params string[] used)
    {
        OneArchive host = new OneArchive(archive);
        return this.OverviewAsync(host, host, used);
    }

    /// <summary>
    /// The overview of a panel just started on a host
    /// </summary>
    /// <param name="archives">The archives of the host</param>
    /// <param name="disks">The disks of the host</param>
    /// <param name="used">The names of the archives its music is on</param>
    /// <returns>The overview</returns>
    private async Task<StorageOverview> OverviewAsync(IArchiveHost archives, OneArchive disks, string[] used)
    {
        IOptions<PanelOptions> options = Options.Create(new PanelOptions { DataRoot = this._folder });
        ApplianceStore store = new ApplianceStore(options);
        await store.UpdateAsync(settings => settings with { Music = used.Select(name => new MusicLocation(MusicLocationKind.Archive, name, $"/srv/music/{name}")).ToList() });
        return new StorageOverview(archives, disks, disks, store, options);
    }

    #endregion

    #region Nested types

    /// <summary>
    /// A host with an archive and one disk of it
    /// </summary>
    /// <param name="archive">The archive</param>
    private sealed class OneArchive(Archive archive) : IArchiveHost, IDiskHealthReader, IDiskInventory
    {
        /// <inheritdoc />
        public Task<IReadOnlyList<Archive>> ArchivesAsync(CancellationToken cancellation) => Task.FromResult<IReadOnlyList<Archive>>([archive]);

        /// <inheritdoc />
        public Task<(long Used, long Available)> SpaceAsync(string name, CancellationToken cancellation) => Task.FromResult((1L, 3L));

        /// <inheritdoc />
        public async Task<IReadOnlyList<Disk>> AllDisksAsync(CancellationToken cancellation)
        {
            await Task.Yield();
            return [new Disk("/dev/sda", "/dev/disk/by-id/ata-a", "A", "S-A", 4, "sata", [])];
        }

        /// <inheritdoc />
        public Task<DiskHealth> ReadAsync(string device, CancellationToken cancellation) =>
            Task.FromResult(new DiskHealth(true, false, 30, 60, 0, null, 1, null, false));

        /// <inheritdoc />
        public Task<IReadOnlyList<Disk>> DisksAsync(CancellationToken cancellation) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task ReplaceAsync(string name, string member, string disk, CancellationToken cancellation) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task ScrubAsync(string name, CancellationToken cancellation) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task AttachAsync(string name, string target, string disk, CancellationToken cancellation) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task<IReadOnlyList<string>> ImportableAsync(CancellationToken cancellation) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task ImportAsync(string name, CancellationToken cancellation) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task ExportAsync(string name, CancellationToken cancellation) => throw new NotSupportedException();
    }

    #endregion
}
