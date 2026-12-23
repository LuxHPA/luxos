namespace LuxOs.Panel.Storage;

/// <summary>
/// The ZFS archives of the host: their state, the replacement and the addition of disks, and their import and export
/// </summary>
public interface IArchiveHost
{
    #region Methods

    /// <summary>
    /// Reads the archives imported on the host
    /// </summary>
    /// <param name="cancellation">Cancels the reading</param>
    /// <returns>The archives</returns>
    Task<IReadOnlyList<Archive>> ArchivesAsync(CancellationToken cancellation);

    /// <summary>
    /// The space for music of an archive: what its music takes and what is left
    /// </summary>
    /// <param name="name">The archive</param>
    /// <param name="cancellation">Cancels the reading</param>
    /// <returns>The bytes used and the bytes available</returns>
    Task<(long Used, long Available)> SpaceAsync(string name, CancellationToken cancellation);

    /// <summary>
    /// Replaces a disk of an archive with a new disk, which the archive rebuilds from the others
    /// </summary>
    /// <param name="name">The archive</param>
    /// <param name="member">The identifier in the pool of the disk replaced</param>
    /// <param name="disk">The stable path of the new disk</param>
    /// <param name="cancellation">Cancels the request</param>
    /// <returns>A task that completes when the rebuild started</returns>
    Task ReplaceAsync(string name, string member, string disk, CancellationToken cancellation);

    /// <summary>
    /// Starts a check of every block of an archive, which repairs what a copy or the parity can
    /// </summary>
    /// <param name="name">The archive</param>
    /// <param name="cancellation">Cancels the request</param>
    /// <returns>A task that completes when the check started</returns>
    Task ScrubAsync(string name, CancellationToken cancellation);

    /// <summary>
    /// Adds a disk to a group of an archive: one more copy for a mirror, one more disk of space for a RAIDZ group
    /// </summary>
    /// <param name="name">The archive</param>
    /// <param name="target">The group for a RAIDZ group, a disk of the group for a mirror</param>
    /// <param name="disk">The stable path of the new disk</param>
    /// <param name="cancellation">Cancels the request</param>
    /// <returns>A task that completes when the rebuild or the expansion started</returns>
    Task AttachAsync(string name, string target, string disk, CancellationToken cancellation);

    /// <summary>
    /// The archives on the disks of the host that are not imported and can be, with or without all their disks
    /// </summary>
    /// <param name="cancellation">Cancels the search</param>
    /// <returns>Their names</returns>
    Task<IReadOnlyList<string>> ImportableAsync(CancellationToken cancellation);

    /// <summary>
    /// Imports an archive found on the disks of the host as it is, mounted in the folder of the music under its name
    /// </summary>
    /// <param name="name">The archive</param>
    /// <param name="cancellation">Cancels the import</param>
    /// <returns>A task that completes when the archive is imported</returns>
    Task ImportAsync(string name, CancellationToken cancellation);

    /// <summary>
    /// Exports an archive: its disks keep the music and the host lets them go
    /// </summary>
    /// <param name="name">The archive</param>
    /// <param name="cancellation">Cancels the export</param>
    /// <returns>A task that completes when the archive is exported</returns>
    Task ExportAsync(string name, CancellationToken cancellation);

    #endregion
}

/// <summary>
/// The SMART data of the disks of the host
/// </summary>
public interface IDiskHealthReader
{
    #region Methods

    /// <summary>
    /// Reads the health of a disk without waking it when it sleeps
    /// </summary>
    /// <param name="device">The device of the disk, as <c>/dev/sda</c></param>
    /// <param name="cancellation">Cancels the reading</param>
    /// <returns>The health</returns>
    Task<DiskHealth> ReadAsync(string device, CancellationToken cancellation);

    #endregion
}
