using LuxOs.Panel.Components.Design;
using LuxOs.Panel.Interface;
using LuxOs.Panel.Storage;
using Microsoft.Extensions.Localization;

namespace LuxOs.Panel.Localization;

/// <summary>
/// The storage as the pages tell it: the sources of the music, the state, the mode and the last check of an archive,
/// the health of a disk, with the tones of their tags
/// </summary>
public static class StorageTexts
{
    #region Public methods

    /// <summary>
    /// The name of a source of music
    /// </summary>
    /// <param name="texts">The texts of the interface</param>
    /// <param name="location">The source</param>
    /// <returns>The name</returns>
    public static string SourceTitle(this IStringLocalizer<Strings> texts, MusicLocation location) => location.Kind switch
    {
        MusicLocationKind.SystemFolder => texts["setup.music.systemDisk"],
        MusicLocationKind.Share => texts["storage.titles.share", location.Key],
        MusicLocationKind.Archive => texts["storage.titles.archive", location.Key],
        _ => texts["storage.titles.volume", location.Label ?? location.Key],
    };

    /// <summary>
    /// The space used of the total
    /// </summary>
    /// <param name="texts">The texts of the interface</param>
    /// <param name="used">The bytes used</param>
    /// <param name="total">The bytes in all</param>
    /// <returns>The text</returns>
    public static string SpaceOf(this IStringLocalizer<Strings> texts, long used, long total) =>
        texts["storage.spaceOf", Quantities.Bytes(used), Quantities.Bytes(total)];

    /// <summary>
    /// The state of an archive
    /// </summary>
    /// <param name="texts">The texts of the interface</param>
    /// <param name="archive">The archive</param>
    /// <returns>The text</returns>
    public static string ArchiveState(this IStringLocalizer<Strings> texts, Archive archive) =>
        texts["storage.states." + (archive.Lost ? "lost" : archive.Resilvering ? "restoring" : archive.Expanding ? "expanding" : archive.Protected ? (archive.Mode == ArchiveMode.Single ? "online" : "protected") : "unprotected")];

    /// <summary>
    /// The tone of the state of an archive
    /// </summary>
    /// <param name="archive">The archive</param>
    /// <returns>The tone</returns>
    public static LuxTone ArchiveTone(Archive archive) =>
        archive.Lost ? LuxTone.Error : archive.Resilvering || archive.Expanding ? LuxTone.Accent : archive.Protected ? LuxTone.Good : LuxTone.Error;

    /// <summary>
    /// The name of the mode of an archive
    /// </summary>
    /// <param name="texts">The texts of the interface</param>
    /// <param name="archive">The archive</param>
    /// <returns>The name, a dash when the mode is not known</returns>
    public static string ModeName(this IStringLocalizer<Strings> texts, Archive archive) =>
        archive.Mode is ArchiveMode mode ? texts["setup.music.modes." + mode.Key] : "—";

    /// <summary>
    /// The mode of an archive with how many disks it survives the loss of
    /// </summary>
    /// <param name="texts">The texts of the interface</param>
    /// <param name="archive">The archive</param>
    /// <returns>The text</returns>
    public static string ModeText(this IStringLocalizer<Strings> texts, Archive archive)
    {
        if (archive.Mode is not ArchiveMode mode)
            return "—";
        int tolerated = mode.FailuresTolerated(archive.Members.Count(member => !member.Replacing || member.State == Archive.Online));
        string survives = tolerated switch
        {
            0 => texts["storage.survives.none"],
            1 => texts["storage.survives.one"],
            _ => texts["storage.survives.many", tolerated],
        };
        return $"{texts["setup.music.modes." + mode.Key]}: {survives}";
    }

    /// <summary>
    /// When the last check of an archive ended, with its errors, or its progress while it runs
    /// </summary>
    /// <param name="texts">The texts of the interface</param>
    /// <param name="archive">The archive</param>
    /// <returns>The text</returns>
    public static string CheckText(this IStringLocalizer<Strings> texts, Archive archive) => archive.Scan switch
    {
        { Function: ArchiveScan.Scrub, State: ArchiveScan.Scanning } scan => texts["storage.checking", Quantities.Percent(scan.Progress(DateTimeOffset.UtcNow).Percent)],
        { Function: ArchiveScan.Scrub, State: ArchiveScan.Finished, End: DateTimeOffset end } scan =>
            scan.Errors > 0 ? $"{Quantities.Time(end)} · {texts["storage.errors", scan.Errors]}" : Quantities.Time(end),
        _ => "—",
    };

    /// <summary>
    /// The health of a disk
    /// </summary>
    /// <param name="texts">The texts of the interface</param>
    /// <param name="health">The health, none when it was not read</param>
    /// <returns>The text</returns>
    public static string HealthText(this IStringLocalizer<Strings> texts, DiskHealth? health) => texts["storage.health." + health switch
    {
        null => "unknown",
        { Asleep: true } => "asleep",
        { Failing: true } => "failing",
        { Hot: true } => "hot",
        { Passed: true } => "good",
        _ => "unknown",
    }];

    /// <summary>
    /// The tone of the health of a disk
    /// </summary>
    /// <param name="health">The health</param>
    /// <returns>The tone</returns>
    public static LuxTone HealthTone(DiskHealth? health) => health switch
    {
        { Failing: true } or { Hot: true } => LuxTone.Error,
        { Passed: true } => LuxTone.Good,
        _ => LuxTone.Neutral,
    };

    /// <summary>
    /// The health of a disk with its temperature and its wear, those known
    /// </summary>
    /// <param name="texts">The texts of the interface</param>
    /// <param name="health">The health</param>
    /// <returns>The text</returns>
    public static string HealthDetail(this IStringLocalizer<Strings> texts, DiskHealth? health)
    {
        List<string> parts = [texts.HealthText(health)];
        if (health?.TemperatureCelsius is int celsius)
            parts.Add(Quantities.Celsius(celsius));
        if (health?.WearPercent is int wear)
            parts.Add(texts["storage.wearOf", Quantities.Percent(wear)]);
        return string.Join(" · ", parts);
    }

    #endregion
}
