namespace LuxOs.Panel.Storage;

/// <summary>
/// The disks of the host that can hold music
/// </summary>
public interface IDiskInventory
{
    #region Methods

    /// <summary>
    /// Reads the disks
    /// </summary>
    /// <param name="cancellation">Cancels the reading</param>
    /// <returns>The disks, without the system disk</returns>
    Task<IReadOnlyList<Disk>> DisksAsync(CancellationToken cancellation);

    /// <summary>
    /// Reads every disk, the system disk included
    /// </summary>
    /// <param name="cancellation">Cancels the reading</param>
    /// <returns>The disks</returns>
    Task<IReadOnlyList<Disk>> AllDisksAsync(CancellationToken cancellation);

    #endregion
}
