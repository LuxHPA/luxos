using System.Globalization;
using System.Text.RegularExpressions;
using LuxOs.Panel.Catalog;
using LuxOs.Panel.Setup;

namespace LuxOs.Panel.Backup;

/// <summary>
/// What a backup leaves out of the data of the appliance: the programs, the caches and the logs the catalog names for
/// each service, the bundles of the system updates, the sound card of the board, and the working folders of the panel.
/// Everything else of the data goes in: the configuration of the appliance with its name, LuxDSP, LuxController, the identity of
/// LuxPlayer and its LuxDSP server, the preferences, playlists and plugins of LMS, the library of the other media
/// servers with their accounts, the account of the music share, the certificate and the settings of remote access and of
/// the backups
/// </summary>
public sealed class BackupSelection
{
    #region Constants

    /// <summary>
    /// The file, in the folder of the panel, of the services a backup stopped and has still to start
    /// </summary>
    public const string StoppedFile = "backup-stopped.json";

    /// <summary>
    /// The configuration of the appliance while a restore writes the rest of the data
    /// </summary>
    public const string RestoredConfiguration = ApplianceStore.FileName + ".restored";

    #endregion

    #region Static fields

    /// <summary>
    /// The paths of the appliance itself left out, under the data, with their contents
    /// </summary>
    private static readonly string[] s_excluded =
    [
        "sound-card",
        RestoredConfiguration,
        "luxos.download",
        "luxos.upload",
        "panel/share-test",
        "panel/restore",
        "panel/" + StoppedFile,
        // A restored appliance starts with the support access off, and the panel lists again the services it installs
        "ssh",
        "console",
    ];

    #endregion

    #region Fields

    /// <summary>
    /// The paths left out, of the appliance and of its services
    /// </summary>
    private readonly IReadOnlyList<string> _excluded;

    /// <summary>
    /// The paths that go in, inside a path left out
    /// </summary>
    private readonly IReadOnlyList<string> _kept;

    #endregion

    #region Constructor

    /// <summary>
    /// Creates the selection
    /// </summary>
    /// <param name="catalog">The catalog, with the paths of the services</param>
    public BackupSelection(ServiceCatalog catalog)
    {
        this._excluded = [.. s_excluded, .. catalog.All.SelectMany(entry => entry.BackupExcluded)];
        this._kept = catalog.All.SelectMany(entry => entry.BackupKept).ToList();
    }

    #endregion

    #region Public methods

    /// <summary>
    /// Whether a path of the data is left out; a folder that leads to a path that goes in is not
    /// </summary>
    /// <param name="relative">The path, under the data, with slashes</param>
    /// <returns>Whether it is left out</returns>
    public bool Excluded(string relative) =>
        this._excluded.Any(excluded => Within(relative, excluded))
        && !this._kept.Any(kept => Within(relative, kept) || Within(kept, relative));

    /// <summary>
    /// Whether a path is a folder or lies in it
    /// </summary>
    /// <param name="path">The path</param>
    /// <param name="folder">The folder</param>
    /// <returns>Whether it is</returns>
    public static bool Within(string path, string folder) => path == folder || path.StartsWith(folder + "/", StringComparison.Ordinal);

    #endregion
}

/// <summary>
/// When the backups run: every day or once a week, at an hour, in the time zone of the appliance
/// </summary>
/// <param name="Frequency">How often</param>
/// <param name="Day">The day, for a weekly backup</param>
/// <param name="Hour">The hour, from 0 to 23</param>
public sealed record BackupSchedule(BackupFrequency Frequency, DayOfWeek Day, int Hour)
{
    #region Public methods

    /// <summary>
    /// The first time of the schedule after a moment
    /// </summary>
    /// <param name="after">The moment</param>
    /// <param name="zone">The time zone of the appliance</param>
    /// <returns>The time</returns>
    public DateTimeOffset Next(DateTimeOffset after, TimeZoneInfo zone)
    {
        DateTime local = TimeZoneInfo.ConvertTime(after, zone).DateTime;
        for (DateTime day = local.Date; ; day = day.AddDays(1))
        {
            if (this.Frequency == BackupFrequency.Weekly && day.DayOfWeek != this.Day)
                continue;
            DateTime candidate = day.AddHours(this.Hour);
            // An hour the clocks skip runs an hour later
            if (zone.IsInvalidTime(candidate))
                candidate = candidate.AddHours(1);
            if (candidate > local)
                return new DateTimeOffset(candidate, zone.GetUtcOffset(candidate));
        }
    }

    #endregion

    #region Properties

    /// <summary>
    /// The schedule of a new appliance: on Sunday night at 3
    /// </summary>
    public static BackupSchedule Default { get; } = new BackupSchedule(BackupFrequency.Weekly, DayOfWeek.Sunday, 3);

    #endregion
}

/// <summary>
/// How often the backups run
/// </summary>
public enum BackupFrequency
{
    /// <summary>
    /// Every day
    /// </summary>
    Daily,

    /// <summary>
    /// Once a week
    /// </summary>
    Weekly,
}

/// <summary>
/// A backup file at a destination, named after its appliance and its time: <c>lux-backup-&lt;host&gt;-&lt;UTC time&gt;.tar.zst</c>
/// </summary>
/// <param name="FileName">The name of the file</param>
/// <param name="HostName">The host name of the appliance</param>
/// <param name="Created">When it was made</param>
/// <param name="SizeBytes">Its size</param>
public sealed partial record BackupFile(string FileName, string HostName, DateTimeOffset Created, long SizeBytes)
{
    #region Constants

    /// <summary>
    /// The format of the time in the name
    /// </summary>
    private const string TimeFormat = "yyyyMMdd'T'HHmmss'Z'";

    #endregion

    #region Public methods

    /// <summary>
    /// The name of the file of a backup
    /// </summary>
    /// <param name="hostName">The host name of the appliance</param>
    /// <param name="created">When it is made</param>
    /// <returns>The name</returns>
    public static string NameFor(string hostName, DateTimeOffset created) =>
        $"lux-backup-{hostName}-{created.UtcDateTime.ToString(TimeFormat, CultureInfo.InvariantCulture)}.tar.zst";

    /// <summary>
    /// The name of the file of a backup while it is written, the same for every backup of the appliance: the next one
    /// replaces what a power cut left
    /// </summary>
    /// <param name="hostName">The host name of the appliance</param>
    /// <returns>The name</returns>
    public static string PartialNameFor(string hostName) => $"lux-backup-{hostName}.partial";

    /// <summary>
    /// The backup a file is, by its name
    /// </summary>
    /// <param name="fileName">The name of the file</param>
    /// <param name="sizeBytes">Its size</param>
    /// <returns>The backup, none for a file that is not one</returns>
    public static BackupFile? Parse(string fileName, long sizeBytes)
    {
        Match match = NamePattern().Match(fileName);
        return match.Success && DateTime.TryParseExact(match.Groups[2].Value, TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out DateTime created)
            ? new BackupFile(fileName, match.Groups[1].Value, new DateTimeOffset(created, TimeSpan.Zero), sizeBytes)
            : null;
    }

    /// <summary>
    /// The backups of an appliance to delete so that only the newest stay
    /// </summary>
    /// <param name="files">The backups at the destination, of every appliance</param>
    /// <param name="hostName">The host name of the appliance</param>
    /// <param name="keep">How many to keep, at least one</param>
    /// <returns>The backups to delete</returns>
    public static IReadOnlyList<BackupFile> Expired(IEnumerable<BackupFile> files, string hostName, int keep) =>
        files.Where(file => file.HostName == hostName).OrderByDescending(file => file.Created).Skip(Math.Max(keep, 1)).ToList();

    #endregion

    #region Private methods

    /// <summary>
    /// The name of a backup file: the host name, then the time
    /// </summary>
    /// <returns>The expression</returns>
    [GeneratedRegex(@"^lux-backup-([a-z0-9-]+)-(\d{8}T\d{6}Z)\.tar\.zst$")]
    private static partial Regex NamePattern();

    #endregion
}
