using System.Text.RegularExpressions;

namespace LuxOs.Panel.Storage;

/// <summary>
/// How a new archive spreads the music over its disks, told by what it gives: the space and the disks that can fail
/// </summary>
public sealed class ArchiveMode
{
    #region Static fields

    /// <summary>
    /// One disk, all its space, no disk can fail
    /// </summary>
    public static readonly ArchiveMode Single = new ArchiveMode("single", 1, 1, null);

    /// <summary>
    /// The same music on every disk: the space of one disk, all disks but one can fail
    /// </summary>
    public static readonly ArchiveMode Mirror = new ArchiveMode("mirror", 2, int.MaxValue, "mirror");

    /// <summary>
    /// One disk of parity: the space of all disks but one, one disk can fail
    /// </summary>
    public static readonly ArchiveMode RaidZ1 = new ArchiveMode("raidz1", 3, int.MaxValue, "raidz1");

    /// <summary>
    /// Two disks of parity: the space of all disks but two, two disks can fail
    /// </summary>
    public static readonly ArchiveMode RaidZ2 = new ArchiveMode("raidz2", 4, int.MaxValue, "raidz2");

    /// <summary>
    /// A name ZFS takes for an archive: a letter, then letters, digits, dots, dashes and underscores
    /// </summary>
    private static readonly Regex s_archiveName = new Regex("^[A-Za-z][A-Za-z0-9_.-]{0,31}$");

    /// <summary>
    /// The names ZFS keeps for itself
    /// </summary>
    private static readonly string[] s_reservedNames = ["mirror", "raidz", "raidz1", "raidz2", "raidz3", "draid", "spare", "log", "cache", "special", "dedup"];

    #endregion

    #region Constructor

    /// <summary>
    /// Creates a mode
    /// </summary>
    /// <param name="key">Its key among the texts and in the settings</param>
    /// <param name="minimumDisks">The fewest disks it takes</param>
    /// <param name="maximumDisks">The most disks it takes</param>
    /// <param name="vdev">The type of the group of disks for <c>zpool create</c>, none for a single disk</param>
    private ArchiveMode(string key, int minimumDisks, int maximumDisks, string? vdev)
    {
        this.Key = key;
        this.MinimumDisks = minimumDisks;
        this.MaximumDisks = maximumDisks;
        this.Vdev = vdev;
    }

    #endregion

    #region Public methods

    /// <summary>
    /// Whether ZFS takes a name for a new archive
    /// </summary>
    /// <param name="name">The name</param>
    /// <returns>Whether it is valid</returns>
    public static bool ValidName(string? name) => name is not null && s_archiveName.IsMatch(name) && !s_reservedNames.Contains(name.ToLowerInvariant());

    /// <summary>
    /// The mode suggested for a number of disks: one a single disk, two a mirror, three RAIDZ1, four or more RAIDZ2
    /// </summary>
    /// <param name="disks">The number of disks, at least one</param>
    /// <returns>The mode</returns>
    public static ArchiveMode Suggested(int disks) => disks switch
    {
        1 => Single,
        2 => Mirror,
        3 => RaidZ1,
        _ => RaidZ2,
    };

    /// <summary>
    /// The modes that take a number of disks
    /// </summary>
    /// <param name="disks">The number of disks</param>
    /// <returns>The modes, in the order of <see cref="All"/></returns>
    public static IReadOnlyList<ArchiveMode> For(int disks) =>
        All.Where(mode => disks >= mode.MinimumDisks && disks <= mode.MaximumDisks).ToList();

    /// <summary>
    /// The space for music an archive of this mode has on some disks: the smallest disk sets the share of every disk
    /// </summary>
    /// <param name="sizes">The sizes of the disks, in bytes</param>
    /// <returns>The space, in bytes</returns>
    public long Capacity(IReadOnlyList<long> sizes) => sizes.Min() * this.DataDisks(sizes.Count);

    /// <summary>
    /// How many disks of an archive of this mode can fail with no music lost
    /// </summary>
    /// <param name="disks">The number of disks</param>
    /// <returns>The disks</returns>
    public int FailuresTolerated(int disks) => disks - this.DataDisks(disks);

    /// <summary>
    /// The arguments of <c>zpool create</c> for an archive of this mode: disks with 4K sectors, compressed, without access
    /// times, the music in a folder of its own
    /// </summary>
    /// <param name="name">The name of the archive, also its pool</param>
    /// <param name="disks">The stable paths of the disks</param>
    /// <param name="mountPoint">Where the archive is mounted</param>
    /// <returns>The arguments</returns>
    public IReadOnlyList<string> CreateArguments(string name, IReadOnlyList<string> disks, string mountPoint) =>
    [
        "create", "-f",
        "-o", "ashift=12",
        "-O", "compression=lz4",
        "-O", "atime=off",
        "-O", "xattr=sa",
        "-O", "acltype=posixacl",
        "-O", $"mountpoint={mountPoint}",
        name,
        .. this.Vdev is null ? [] : (string[])[this.Vdev],
        .. disks,
    ];

    /// <summary>
    /// A mode by its key
    /// </summary>
    /// <param name="key">The key</param>
    /// <returns>The mode</returns>
    public static ArchiveMode Of(string key) => All.Single(mode => mode.Key == key);

    #endregion

    #region Private methods

    /// <summary>
    /// The number of disks whose space holds music
    /// </summary>
    /// <param name="disks">The number of disks</param>
    /// <returns>The disks</returns>
    private int DataDisks(int disks) => this.Vdev switch
    {
        "mirror" => 1,
        "raidz1" => disks - 1,
        "raidz2" => disks - 2,
        _ => disks,
    };

    #endregion

    #region Properties

    /// <summary>
    /// The modes, from the simplest
    /// </summary>
    public static IReadOnlyList<ArchiveMode> All { get; } = [Single, Mirror, RaidZ1, RaidZ2];

    /// <summary>
    /// The key of the mode among the texts and in the settings
    /// </summary>
    public string Key { get; }

    /// <summary>
    /// The fewest disks the mode takes
    /// </summary>
    public int MinimumDisks { get; }

    /// <summary>
    /// The most disks the mode takes
    /// </summary>
    public int MaximumDisks { get; }

    /// <summary>
    /// The type of the group of disks for <c>zpool create</c>
    /// </summary>
    private string? Vdev { get; }

    #endregion
}
