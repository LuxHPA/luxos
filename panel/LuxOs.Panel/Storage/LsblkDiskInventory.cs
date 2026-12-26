using LuxOs.Commands;
using LuxOs.Panel.HostSystem;

namespace LuxOs.Panel.Storage;

/// <summary>
/// The disks of the host as lsblk of the host lists them
/// </summary>
/// <param name="shell">The programs of the host</param>
public sealed class LsblkDiskInventory(HostShell shell) : IDiskInventory
{
    #region Public methods

    /// <inheritdoc />
    public async Task<IReadOnlyList<Disk>> DisksAsync(CancellationToken cancellation) =>
        DiskListing.Parse(await shell.RunAsync("lsblk", BlockDevice.Arguments(DiskListing.Columns), null, cancellation));

    /// <inheritdoc />
    public async Task<IReadOnlyList<Disk>> AllDisksAsync(CancellationToken cancellation) =>
        DiskListing.Parse(await shell.RunAsync("lsblk", BlockDevice.Arguments(DiskListing.Columns), null, cancellation), true);

    #endregion
}
