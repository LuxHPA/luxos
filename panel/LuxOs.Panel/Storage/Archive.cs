namespace LuxOs.Panel.Storage;

/// <summary>
/// A ZFS archive of the appliance as <c>zpool status</c> describes it: its state, its groups of disks, its last scan
/// and the expansion of a RAIDZ group in progress
/// </summary>
/// <param name="Name">Its name, also the name of its pool</param>
/// <param name="Guid">The identifier of its pool</param>
/// <param name="State">The state of the pool, as <c>ONLINE</c>, <c>DEGRADED</c>, <c>FAULTED</c> or <c>UNAVAIL</c></param>
/// <param name="Groups">The groups of disks that hold the music</param>
/// <param name="Scan">The last or current scrub or resilver, none when the pool never had one</param>
/// <param name="Expansion">The last or current expansion of a RAIDZ group, none when the pool never had one</param>
/// <param name="ErrorCount">The data errors the pool knows of</param>
/// <param name="AllocatedBytes">The raw space in use on the disks</param>
/// <param name="TotalBytes">The raw space of the disks</param>
public sealed record Archive(
    string Name,
    string Guid,
    string State,
    IReadOnlyList<ArchiveGroup> Groups,
    ArchiveScan? Scan,
    ArchiveExpansion? Expansion,
    long ErrorCount,
    long AllocatedBytes,
    long TotalBytes)
{
    #region Constants

    /// <summary>
    /// The state of a pool or a disk that works
    /// </summary>
    public const string Online = "ONLINE";

    #endregion

    #region Properties

    /// <summary>
    /// How the archive spreads the music over its disks, read from its first group; none for a layout the panel does not
    /// create
    /// </summary>
    public ArchiveMode? Mode => this.Groups switch
    {
        [{ Type: "disk" }] => ArchiveMode.Single,
        [{ Type: "mirror" }] => ArchiveMode.Mirror,
        [{ Type: "raidz", Name: var name }] when name.StartsWith("raidz1", StringComparison.Ordinal) => ArchiveMode.RaidZ1,
        [{ Type: "raidz", Name: var name }] when name.StartsWith("raidz2", StringComparison.Ordinal) => ArchiveMode.RaidZ2,
        _ => null,
    };

    /// <summary>
    /// The disks of the archive, in the order of their groups
    /// </summary>
    public IEnumerable<ArchiveMember> Members => this.Groups.SelectMany(group => group.Members);

    /// <summary>
    /// Whether a resilver rebuilds the protection of the archive now
    /// </summary>
    public bool Resilvering => this.Scan is { Function: ArchiveScan.Resilver, State: ArchiveScan.Scanning };

    /// <summary>
    /// Whether a RAIDZ group takes in a new disk now
    /// </summary>
    public bool Expanding => this.Expansion is { State: ArchiveScan.Scanning };

    /// <summary>
    /// Whether every disk works and no rebuild runs: the archive keeps the music when the disks it tolerates fail
    /// </summary>
    public bool Protected => this.State == Online && !this.Resilvering && this.Members.All(member => member.State == Online);

    /// <summary>
    /// Whether the pool lost music: it no longer opens
    /// </summary>
    public bool Lost => this.State is "FAULTED" or "UNAVAIL" or "SUSPENDED";

    #endregion
}

/// <summary>
/// A group of disks of an archive: a mirror, a RAIDZ group, or a single disk, which is its own group
/// </summary>
/// <param name="Name">Its name, as <c>mirror-0</c>, <c>raidz1-0</c> or the name of the disk</param>
/// <param name="Type">Its type, as <c>disk</c>, <c>mirror</c> or <c>raidz</c></param>
/// <param name="State">Its state</param>
/// <param name="Members">Its disks; a disk being replaced shows both the old and the new disk</param>
public sealed record ArchiveGroup(string Name, string Type, string State, IReadOnlyList<ArchiveMember> Members);

/// <summary>
/// A disk of an archive
/// </summary>
/// <param name="Name">Its name in the pool, the identifier of a missing disk</param>
/// <param name="Guid">Its identifier in the pool, which names it whether it is there or not</param>
/// <param name="Path">Its device, or for a missing disk the device it was</param>
/// <param name="State">Its state, as <c>ONLINE</c>, <c>FAULTED</c>, <c>REMOVED</c> or <c>CANT_OPEN</c></param>
/// <param name="SizeBytes">The size of the disk the pool can replace it with at least, when known</param>
/// <param name="Errors">Its read, write and checksum errors</param>
/// <param name="Replacing">Whether it is the old or the new disk of a replacement</param>
public sealed record ArchiveMember(string Name, string Guid, string? Path, string State, long? SizeBytes, long Errors, bool Replacing)
{
    #region Properties

    /// <summary>
    /// The identifier of the disk under <c>/dev/disk/by-id</c>, without its partition, when its device tells it
    /// </summary>
    public string? DiskId => this.Path is string path && path.StartsWith("/dev/disk/by-id/", StringComparison.Ordinal)
        ? System.Text.RegularExpressions.Regex.Replace(path["/dev/disk/by-id/".Length..], "-part[0-9]+$", string.Empty)
        : null;

    #endregion
}

/// <summary>
/// A scrub or a resilver of an archive
/// </summary>
/// <param name="Function">What it does: <c>SCRUB</c> or <c>RESILVER</c></param>
/// <param name="State">Where it is: <c>SCANNING</c>, <c>FINISHED</c> or <c>CANCELED</c></param>
/// <param name="Start">When it started</param>
/// <param name="End">When it ended</param>
/// <param name="ToExamine">The bytes it has to go through</param>
/// <param name="Skipped">The bytes it skips</param>
/// <param name="Issued">The bytes it went through so far</param>
/// <param name="Errors">The errors it found and could not repair</param>
/// <param name="Repaired">The bytes it repaired</param>
/// <param name="PassStart">When its current pass started</param>
/// <param name="PassIssued">The bytes its current pass went through</param>
/// <param name="PausedSeconds">The seconds its current pass spent paused</param>
public sealed record ArchiveScan(
    string Function,
    string State,
    DateTimeOffset? Start,
    DateTimeOffset? End,
    long ToExamine,
    long Skipped,
    long Issued,
    long Errors,
    long Repaired,
    DateTimeOffset? PassStart,
    long PassIssued,
    long PausedSeconds)
{
    #region Constants

    /// <summary>
    /// The scan that checks every block
    /// </summary>
    public const string Scrub = "SCRUB";

    /// <summary>
    /// The scan that rebuilds a disk
    /// </summary>
    public const string Resilver = "RESILVER";

    /// <summary>
    /// A scan that runs
    /// </summary>
    public const string Scanning = "SCANNING";

    /// <summary>
    /// A scan that ended
    /// </summary>
    public const string Finished = "FINISHED";

    /// <summary>
    /// The lowest speed that gives an estimate of the time left, as <c>zpool status</c> has it: 10 MiB a second
    /// </summary>
    private const long EstimateRate = 10L * 1024 * 1024;

    #endregion

    #region Public methods

    /// <summary>
    /// The progress at a moment, as <c>zpool status</c> computes it: the share of the bytes issued, and the time left at
    /// the speed of the current pass once that speed is high enough to tell
    /// </summary>
    /// <param name="now">The moment</param>
    /// <returns>The progress</returns>
    public ScanProgress Progress(DateTimeOffset now)
    {
        long total = Math.Max(this.ToExamine - this.Skipped, 0);
        double percent = total == 0 ? 0 : Math.Clamp(100.0 * this.Issued / total, 0, 100);
        long elapsed = this.PassStart is DateTimeOffset start ? (long)(now - start).TotalSeconds - this.PausedSeconds : 0;
        long rate = this.PassIssued / Math.Max(elapsed, 1);
        TimeSpan? left = total >= this.Issued && rate >= EstimateRate ? TimeSpan.FromSeconds((total - this.Issued) / rate) : null;
        return new ScanProgress(percent, left);
    }

    #endregion
}

/// <summary>
/// The expansion of a RAIDZ group by a new disk
/// </summary>
/// <param name="State">Where it is: <c>SCANNING</c> or <c>FINISHED</c></param>
/// <param name="Start">When it started</param>
/// <param name="ToReflow">The bytes it spreads anew</param>
/// <param name="Reflowed">The bytes it spread so far</param>
public sealed record ArchiveExpansion(string State, DateTimeOffset? Start, long ToReflow, long Reflowed)
{
    #region Public methods

    /// <summary>
    /// The progress at a moment: the share spread, and the time left at the average speed so far
    /// </summary>
    /// <param name="now">The moment</param>
    /// <returns>The progress</returns>
    public ScanProgress Progress(DateTimeOffset now)
    {
        double percent = this.ToReflow == 0 ? 0 : Math.Clamp(100.0 * this.Reflowed / this.ToReflow, 0, 100);
        double elapsed = this.Start is DateTimeOffset start ? (now - start).TotalSeconds : 0;
        TimeSpan? left = this.Reflowed > 0 && elapsed > 0 && this.ToReflow >= this.Reflowed
            ? TimeSpan.FromSeconds((this.ToReflow - this.Reflowed) / (this.Reflowed / elapsed))
            : null;
        return new ScanProgress(percent, left);
    }

    #endregion
}

/// <summary>
/// How far a scan or an expansion is
/// </summary>
/// <param name="Percent">The share done</param>
/// <param name="Left">The time left, when the speed tells it</param>
public sealed record ScanProgress(double Percent, TimeSpan? Left);
