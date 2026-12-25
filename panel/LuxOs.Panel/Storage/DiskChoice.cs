namespace LuxOs.Panel.Storage;

/// <summary>
/// The disks that can join an archive, in place of a failed disk or as one more disk of a group: disks that belong to
/// no archive, hold no music in use and no backups, and are large enough
/// </summary>
public static class DiskChoice
{
    #region Public methods

    /// <summary>
    /// The disks that belong to no archive and hold no filesystem among the sources of the music or with the backups
    /// </summary>
    /// <param name="disks">The disks</param>
    /// <param name="archives">The archives</param>
    /// <param name="music">The sources of the music</param>
    /// <param name="backups">The identifier of the filesystem the backups go to, if any</param>
    /// <returns>The free disks</returns>
    public static IEnumerable<Disk> Free(IReadOnlyList<Disk> disks, IReadOnlyList<Archive> archives, IReadOnlyList<MusicLocation> music, string? backups) =>
        disks.Where(disk => !disk.System
                            && ArchiveOf(disk, archives) is null
                            && !disk.Volumes.Any(volume => volume.Uuid == backups || music.Any(location => location.Kind == MusicLocationKind.Volume && location.Key == volume.Uuid)));

    /// <summary>
    /// The disks taken for an archive, among the disks the host has now
    /// </summary>
    /// <param name="disks">The disks of the host</param>
    /// <param name="stablePaths">The stable paths of the disks taken</param>
    /// <returns>The disks</returns>
    /// <exception cref="InvalidOperationException">A disk taken is gone</exception>
    public static IReadOnlyList<Disk> Taken(IReadOnlyList<Disk> disks, IReadOnlyCollection<string> stablePaths)
    {
        List<Disk> taken = disks.Where(disk => stablePaths.Contains(disk.StablePath)).ToList();
        return taken.Count == stablePaths.Count
            ? taken
            : throw new InvalidOperationException($"{string.Join(", ", stablePaths.Except(taken.Select(disk => disk.StablePath)))} is no longer attached");
    }

    /// <summary>
    /// The disks that can take the place of a disk of an archive: at least as large as the disk replaced, or as the
    /// largest disk of its group when its size is not known
    /// </summary>
    /// <param name="archive">The archive</param>
    /// <param name="member">The disk replaced</param>
    /// <param name="disks">The disks of the host that can hold music</param>
    /// <param name="archives">Every archive of the host</param>
    /// <param name="music">The sources of the music</param>
    /// <param name="backups">The identifier of the filesystem the backups go to, if any</param>
    /// <returns>The disks, the smallest first</returns>
    public static IReadOnlyList<Disk> Replacements(Archive archive, ArchiveMember member, IReadOnlyList<Disk> disks, IReadOnlyList<Archive> archives, IReadOnlyList<MusicLocation> music, string? backups)
    {
        ArchiveGroup group = archive.Groups.First(group => group.Members.Contains(member));
        long needed = member.SizeBytes ?? group.Members.Max(other => other.SizeBytes ?? 0);
        return Free(disks, archives, music, backups).Where(disk => disk.SizeBytes >= needed).OrderBy(disk => disk.SizeBytes).ToList();
    }

    /// <summary>
    /// The disks that can be added to the group of an archive that takes more disks, a mirror or a RAIDZ group: at
    /// least as large as the largest disk of the group
    /// </summary>
    /// <param name="group">The group</param>
    /// <param name="disks">The disks of the host that can hold music</param>
    /// <param name="archives">Every archive of the host</param>
    /// <param name="music">The sources of the music</param>
    /// <param name="backups">The identifier of the filesystem the backups go to, if any</param>
    /// <returns>The disks, the smallest first</returns>
    public static IReadOnlyList<Disk> Additions(ArchiveGroup group, IReadOnlyList<Disk> disks, IReadOnlyList<Archive> archives, IReadOnlyList<MusicLocation> music, string? backups)
    {
        long needed = group.Members.Max(member => member.SizeBytes ?? 0);
        return Free(disks, archives, music, backups).Where(disk => disk.SizeBytes >= needed).OrderBy(disk => disk.SizeBytes).ToList();
    }

    /// <summary>
    /// Whether a group takes one more disk: a mirror or a RAIDZ group that works, in an archive with no rebuild and no
    /// expansion running
    /// </summary>
    /// <param name="archive">The archive</param>
    /// <param name="group">The group</param>
    /// <returns>Whether it takes one</returns>
    public static bool Expandable(Archive archive, ArchiveGroup group) =>
        group.Type is "mirror" or "raidz" && archive.Protected && !archive.Expanding;

    /// <summary>
    /// Whether a disk of an archive is to be replaced: it no longer works and is not the new disk of a replacement
    /// </summary>
    /// <param name="archive">The archive</param>
    /// <param name="member">The disk</param>
    /// <returns>Whether it is to be replaced</returns>
    public static bool Replaceable(Archive archive, ArchiveMember member) =>
        member.State != Archive.Online && !member.Replacing && !archive.Lost && !archive.Resilvering && archive.Mode != ArchiveMode.Single;

    /// <summary>
    /// The archive a disk belongs to, by its stable path or its device
    /// </summary>
    /// <param name="disk">The disk</param>
    /// <param name="archives">The archives</param>
    /// <returns>The archive, none when the disk belongs to none</returns>
    public static Archive? ArchiveOf(Disk disk, IReadOnlyList<Archive> archives) =>
        archives.FirstOrDefault(archive => archive.Members.Any(member => Holds(member, disk)));

    /// <summary>
    /// Whether a disk of an archive is a disk of the host
    /// </summary>
    /// <param name="member">The disk of the archive</param>
    /// <param name="disk">The disk of the host</param>
    /// <returns>Whether they are the same disk</returns>
    public static bool Holds(ArchiveMember member, Disk disk) =>
        (member.DiskId is string id && disk.StablePath == $"/dev/disk/by-id/{id}")
        || (member.Path is string path && path.StartsWith(disk.Path, StringComparison.Ordinal) && (path.Length == disk.Path.Length || char.IsAsciiDigit(path[disk.Path.Length]) || path[disk.Path.Length] == 'p'));

    #endregion
}
