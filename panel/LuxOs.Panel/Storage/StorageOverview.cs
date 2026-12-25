using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LuxOs.Panel.Alerts;
using LuxOs.Panel.Configuration;
using LuxOs.Panel.Interface;
using LuxOs.Panel.Setup;
using Microsoft.Extensions.Options;

namespace LuxOs.Panel.Storage;

/// <summary>
/// The storage of the appliance as a whole: its archives with their space and their disks, and every disk of the host
/// with its health. A reading lasts a minute, so the pages and the alerts share it; the faults it finds are alerts of
/// the panel. The disks of the archives are remembered with their maker, model, serial number and size, which tell a
/// disk that is gone, and so is the last check of each archive, since a pool keeps only its last scan and a rebuild takes
/// its place
/// </summary>
public sealed class StorageOverview : IAlertSource
{
    #region Static fields

    /// <summary>
    /// How long a reading lasts
    /// </summary>
    private static readonly TimeSpan s_lifetime = TimeSpan.FromMinutes(1);

    /// <summary>
    /// The format of the files of what is remembered of the archives
    /// </summary>
    private static readonly JsonSerializerOptions s_json = new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true };

    #endregion

    #region Fields

    /// <summary>
    /// The archives of the host
    /// </summary>
    private readonly IArchiveHost _archives;

    /// <summary>
    /// The SMART data of the disks
    /// </summary>
    private readonly IDiskHealthReader _health;

    /// <summary>
    /// The disks of the host
    /// </summary>
    private readonly IDiskInventory _inventory;

    /// <summary>
    /// The configuration of the appliance, with the archives it uses
    /// </summary>
    private readonly ApplianceStore _store;

    /// <summary>
    /// The file of the disks of the archives
    /// </summary>
    private readonly string _membersFile;

    /// <summary>
    /// The file of the last checks of the archives
    /// </summary>
    private readonly string _checksFile;

    /// <summary>
    /// Lets one reading run at a time
    /// </summary>
    private readonly SemaphoreSlim _reading = new SemaphoreSlim(1, 1);

    /// <summary>
    /// When each fault was first seen, by its key
    /// </summary>
    private readonly Dictionary<string, DateTimeOffset> _firstSeen = [];

    /// <summary>
    /// The disks of the archives, by their identifier in their pool
    /// </summary>
    private readonly Dictionary<string, DiskDescription> _members;

    /// <summary>
    /// The last check that ended of each archive, by the identifier of its pool
    /// </summary>
    private readonly Dictionary<string, ArchiveScan> _checks;

    /// <summary>
    /// The last reading
    /// </summary>
    private StorageSnapshot? _snapshot;

    #endregion

    #region Constructor

    /// <summary>
    /// Creates the overview
    /// </summary>
    /// <param name="archives">The archives of the host</param>
    /// <param name="health">The SMART data of the disks</param>
    /// <param name="inventory">The disks of the host</param>
    /// <param name="store">The configuration of the appliance</param>
    /// <param name="options">The settings of the panel</param>
    public StorageOverview(IArchiveHost archives, IDiskHealthReader health, IDiskInventory inventory, ApplianceStore store, IOptions<PanelOptions> options)
    {
        this._archives = archives;
        this._health = health;
        this._inventory = inventory;
        this._store = store;
        this._membersFile = Path.Combine(options.Value.DataRoot, "panel", "archive-disks.json");
        this._checksFile = Path.Combine(options.Value.DataRoot, "panel", "archive-checks.json");
        this._members = Remembered<DiskDescription>(this._membersFile);
        this._checks = Remembered<ArchiveScan>(this._checksFile);
    }

    #endregion

    #region Public methods

    /// <summary>
    /// The storage, from the last reading while it lasts
    /// </summary>
    /// <param name="fresh">Whether to read again whatever the age of the last reading</param>
    /// <param name="cancellation">Cancels the reading</param>
    /// <returns>The storage</returns>
    /// <remarks>It runs apart from the page that asks for it, which would keep the others waiting if it stopped</remarks>
    public Task<StorageSnapshot> ReadAsync(bool fresh, CancellationToken cancellation) => Task.Run(async () =>
    {
        await this._reading.WaitAsync(cancellation);
        try
        {
            if (fresh || this._snapshot is null || DateTimeOffset.UtcNow - this._snapshot.Time > s_lifetime)
                this._snapshot = await this.ReadHostAsync(cancellation);
            return this._snapshot;
        }
        finally
        {
            this._reading.Release();
        }
    }, cancellation);

    /// <inheritdoc />
    async Task<IReadOnlyList<Alert>> IAlertSource.ReadAsync(CancellationToken cancellation)
    {
        StorageSnapshot snapshot;
        try
        {
            snapshot = await this.ReadAsync(false, cancellation);
        }
        catch (Exception)
        {
            // The storage page tells why the host did not answer; the alerts keep to what it reports
            return [];
        }

        List<(string Key, AlertCode Code, string[] Values)> faults = [];
        foreach (string name in snapshot.Unopened)
            faults.Add(($"unopened:{name}", AlertCode.ArchiveFaulted, [name]));
        foreach (ArchiveView view in snapshot.Archives)
        {
            Archive archive = view.Archive;
            if (archive.Lost)
                faults.Add(($"lost:{archive.Guid}", AlertCode.ArchiveFaulted, [archive.Name]));
            else if (!archive.Protected)
                faults.Add(($"unprotected:{archive.Guid}", AlertCode.ArchiveUnprotected, [archive.Name]));
            if (archive.Scan is { Function: ArchiveScan.Scrub, State: ArchiveScan.Finished, Errors: > 0 } scrub)
                faults.Add(($"scrub:{archive.Guid}:{scrub.End?.ToUnixTimeSeconds()}", AlertCode.ScrubErrors, [archive.Name, scrub.Errors.ToString(System.Globalization.CultureInfo.CurrentCulture)]));
            else if (archive.Scan is { Function: ArchiveScan.Scrub, State: ArchiveScan.Finished, Repaired: > 0 } repair)
                faults.Add(($"repaired:{archive.Guid}:{repair.End?.ToUnixTimeSeconds()}", AlertCode.ScrubRepaired, [archive.Name, Quantities.Bytes(repair.Repaired)]));
        }
        foreach (DiskView disk in snapshot.Disks)
        {
            string name = disk.Disk.Serial is string serial ? $"{disk.Disk.Model} {serial}" : disk.Disk.Model;
            if (disk.Health is { Failing: true })
                faults.Add(($"health:{disk.Disk.StablePath}", AlertCode.DiskHealth, [name]));
            if (disk.Health is { Hot: true, TemperatureCelsius: int celsius })
                faults.Add(($"hot:{disk.Disk.StablePath}", AlertCode.DiskHot, [name, celsius.ToString(System.Globalization.CultureInfo.CurrentCulture)]));
        }

        lock (this._firstSeen)
        {
            foreach (string gone in this._firstSeen.Keys.Except(faults.Select(fault => fault.Key)).ToList())
                this._firstSeen.Remove(gone);
            return faults.Select(fault =>
            {
                DateTimeOffset time = this._firstSeen.TryGetValue(fault.Key, out DateTimeOffset seen) ? seen : this._firstSeen[fault.Key] = DateTimeOffset.UtcNow;
                return new Alert(new Guid(MD5.HashData(Encoding.UTF8.GetBytes(fault.Key))), time, AlertSeverity.Fault, fault.Code, fault.Values, false);
            }).ToList();
        }
    }

    #endregion

    #region Private methods

    /// <summary>
    /// Reads the archives, their space, the disks and their health, and remembers the disks and the last checks of the
    /// archives
    /// </summary>
    /// <param name="cancellation">Cancels the reading</param>
    /// <returns>The storage</returns>
    private async Task<StorageSnapshot> ReadHostAsync(CancellationToken cancellation)
    {
        // The configuration first: an archive added meanwhile is then already among those of the host
        List<string> used = (this._store.Current.Music ?? []).Where(location => location.Kind == MusicLocationKind.Archive).Select(location => location.Key).ToList();
        IReadOnlyList<Archive> archives = await this._archives.ArchivesAsync(cancellation);
        IReadOnlyList<Disk> disks = await this._inventory.AllDisksAsync(cancellation);

        bool learned = false;
        bool ended = false;
        foreach (Archive archive in archives)
        {
            if (archive.Scan is { Function: ArchiveScan.Scrub, State: ArchiveScan.Finished } check && this._checks.GetValueOrDefault(archive.Guid) != check)
            {
                this._checks[archive.Guid] = check;
                ended = true;
            }
            foreach (ArchiveMember member in archive.Members)
            {
                if (disks.FirstOrDefault(disk => DiskChoice.Holds(member, disk)) is Disk disk)
                {
                    DiskDescription description = new DiskDescription(disk.Model, disk.Serial, disk.SizeBytes);
                    if (!this._members.TryGetValue(member.Guid, out DiskDescription? known) || known != description)
                    {
                        this._members[member.Guid] = description;
                        learned = true;
                    }
                }
            }
        }
        if (learned)
            await RememberAsync(this._membersFile, this._members, cancellation);
        if (ended)
            await RememberAsync(this._checksFile, this._checks, cancellation);

        List<ArchiveView> archiveViews = [];
        foreach (Archive archive in archives)
        {
            (long Used, long Available)? space = archive.Lost ? null : await this._archives.SpaceAsync(archive.Name, cancellation);
            archiveViews.Add(new ArchiveView(
                archive,
                space?.Used,
                space?.Available,
                archive.Members.Select(member => new MemberView(member, this._members.GetValueOrDefault(member.Guid))).ToList(),
                this._checks.GetValueOrDefault(archive.Guid)));
        }

        List<DiskView> diskViews = [];
        foreach (Disk disk in disks.Where(disk => !disk.Usb || DiskChoice.ArchiveOf(disk, archives) is not null))
        {
            DiskHealth? health;
            try
            {
                health = await this._health.ReadAsync(disk.Path, cancellation);
            }
            catch (Exception)
            {
                // A disk that gives no SMART data, as some USB bridges, is shown without its health
                health = null;
            }
            diskViews.Add(new DiskView(disk, health, DiskChoice.ArchiveOf(disk, archives)?.Name));
        }
        return new StorageSnapshot(archiveViews, used.Except(archives.Select(archive => archive.Name)).ToList(), diskViews, disks, DateTimeOffset.UtcNow);
    }

    /// <summary>
    /// What a file remembers of the archives
    /// </summary>
    /// <typeparam name="TValue">What it remembers</typeparam>
    /// <param name="file">The file</param>
    /// <returns>The values by their identifier, none without the file</returns>
    private static Dictionary<string, TValue> Remembered<TValue>(string file) => File.Exists(file)
        ? JsonSerializer.Deserialize<Dictionary<string, TValue>>(File.ReadAllText(file), s_json)!
        : [];

    /// <summary>
    /// Writes the file of what is remembered of the archives
    /// </summary>
    /// <typeparam name="TValue">What it remembers</typeparam>
    /// <param name="file">The file</param>
    /// <param name="values">The values by their identifier</param>
    /// <param name="cancellation">Cancels the writing</param>
    /// <returns>A task that completes when the file is written</returns>
    private static async Task RememberAsync<TValue>(string file, Dictionary<string, TValue> values, CancellationToken cancellation)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        await File.WriteAllTextAsync(file, JsonSerializer.Serialize(values, s_json), cancellation);
    }

    #endregion
}

/// <summary>
/// The storage at a moment
/// </summary>
/// <param name="Archives">The archives</param>
/// <param name="Unopened">The archives of the music the host could not open, by name: too many of their disks are missing</param>
/// <param name="Disks">The disks with their health, USB disks only when they belong to an archive</param>
/// <param name="AllDisks">Every disk of the host as lsblk lists it</param>
/// <param name="Time">When it was read</param>
public sealed record StorageSnapshot(IReadOnlyList<ArchiveView> Archives, IReadOnlyList<string> Unopened, IReadOnlyList<DiskView> Disks, IReadOnlyList<Disk> AllDisks, DateTimeOffset Time)
{
    #region Properties

    /// <summary>
    /// The disks of the archives that do not work and that the host does not have
    /// </summary>
    public IReadOnlyList<MemberView> Missing { get; } = Archives
        .SelectMany(view => view.Members)
        .Where(view => view.Member.State != Archive.Online && !AllDisks.Any(disk => DiskChoice.Holds(view.Member, disk)))
        .ToList();

    #endregion
}

/// <summary>
/// An archive with its space and its disks
/// </summary>
/// <param name="Archive">The archive</param>
/// <param name="UsedBytes">The space its music takes, none for an archive that does not open</param>
/// <param name="AvailableBytes">The space left for music</param>
/// <param name="Members">Its disks, each with what the panel remembers of it</param>
/// <param name="LastCheck">Its last check that ended, none when the panel saw none</param>
public sealed record ArchiveView(Archive Archive, long? UsedBytes, long? AvailableBytes, IReadOnlyList<MemberView> Members, ArchiveScan? LastCheck);

/// <summary>
/// A disk of an archive with what the panel remembers of it
/// </summary>
/// <param name="Member">The disk in the archive</param>
/// <param name="Description">Its maker and model, serial number and size, once the panel saw it</param>
public sealed record MemberView(ArchiveMember Member, DiskDescription? Description);

/// <summary>
/// The maker and model, the serial number and the size of a disk
/// </summary>
/// <param name="Model">Its maker and model</param>
/// <param name="Serial">Its serial number</param>
/// <param name="SizeBytes">Its size</param>
public sealed record DiskDescription(string Model, string? Serial, long SizeBytes);

/// <summary>
/// A disk with its health
/// </summary>
/// <param name="Disk">The disk</param>
/// <param name="Health">Its SMART data, none when it gives none</param>
/// <param name="Archive">The archive it belongs to</param>
public sealed record DiskView(Disk Disk, DiskHealth? Health, string? Archive);
