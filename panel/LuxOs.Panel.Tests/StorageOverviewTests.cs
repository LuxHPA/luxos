using LuxOs.Panel.Alerts;
using LuxOs.Panel.Configuration;
using LuxOs.Panel.Setup;
using LuxOs.Panel.Storage;
using Microsoft.Extensions.Options;

namespace LuxOs.Panel.Tests;

/// <summary>
/// What the overview of the storage keeps of an archive beyond what its pool tells
/// </summary>
public sealed class StorageOverviewTests : IDisposable
{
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
        ArchiveMember works = new ArchiveMember("a", "1", "/dev/disk/by-id/ata-a-part1", Archive.Online, 4, 0, false);
        StorageOverview overview = await this.OverviewAsync(new Archive("vault", "9002", Archive.Online, [new ArchiveGroup("ata-a", "disk", Archive.Online, [works])], null, null, 0, 4, 8));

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
        ArchiveMember works = new ArchiveMember("a", "1", "/dev/disk/by-id/ata-a-part1", Archive.Online, 4, 0, false);
        StorageOverview overview = await this.OverviewAsync(new Archive("vault", "9002", Archive.Online, [new ArchiveGroup("ata-a", "disk", Archive.Online, [works])], null, null, 0, 4, 8), "vault", "attic");

        StorageSnapshot snapshot = await overview.ReadAsync(true, CancellationToken.None);
        IReadOnlyList<Alert> alerts = await ((IAlertSource)overview).ReadAsync(CancellationToken.None);

        Assert.Equal(["attic"], snapshot.Unopened);
        Assert.Contains(alerts, alert => alert.Code == AlertCode.ArchiveFaulted && alert.Values.SequenceEqual(["attic"]));
    }

    #endregion

    #region Private methods

    /// <summary>
    /// The overview of a panel just started on a host with an archive
    /// </summary>
    /// <param name="archive">The archive</param>
    /// <param name="used">The names of the archives its music is on</param>
    /// <returns>The overview</returns>
    private async Task<StorageOverview> OverviewAsync(Archive archive, params string[] used)
    {
        OneArchive host = new OneArchive(archive);
        IOptions<PanelOptions> options = Options.Create(new PanelOptions { DataRoot = this._folder });
        ApplianceStore store = new ApplianceStore(options);
        await store.UpdateAsync(settings => settings with { Music = used.Select(name => new MusicLocation(MusicLocationKind.Archive, name, $"/srv/music/{name}")).ToList() });
        return new StorageOverview(host, host, host, store, options);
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
