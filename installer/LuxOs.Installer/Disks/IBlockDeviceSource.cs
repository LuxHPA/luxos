namespace LuxOs.Installer.Disks;

/// <summary>
/// The block devices of the machine, as the JSON of <c>lsblk --json --bytes</c> with the columns of <see cref="BlockDeviceReport"/>
/// </summary>
public interface IBlockDeviceSource
{
    /// <summary>
    /// Reads the block devices
    /// </summary>
    /// <param name="cancellationToken">Stops the reading</param>
    /// <returns>The JSON of lsblk</returns>
    Task<string> ReadAsync(CancellationToken cancellationToken);
}
