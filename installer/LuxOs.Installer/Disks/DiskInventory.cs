using LuxOs.Installer.Configuration;
using Microsoft.Extensions.Options;

namespace LuxOs.Installer.Disks;

/// <summary>
/// The disks of the machine that Lux OS can be installed on
/// </summary>
public sealed class DiskInventory
{
    #region Fields

    /// <summary>
    /// The block devices of the machine
    /// </summary>
    private readonly IBlockDeviceSource _source;

    /// <summary>
    /// The settings of the installer
    /// </summary>
    private readonly InstallerOptions _options;

    #endregion

    #region Constructor

    /// <summary>
    /// Creates the inventory
    /// </summary>
    /// <param name="source">The block devices of the machine</param>
    /// <param name="options">The settings of the installer</param>
    public DiskInventory(IBlockDeviceSource source, IOptions<InstallerOptions> options)
    {
        this._source = source;
        this._options = options.Value;
    }

    #endregion

    #region Public methods

    /// <summary>
    /// Reads the disks
    /// </summary>
    /// <param name="cancellationToken">Stops the reading</param>
    /// <returns>The disks, without the stick</returns>
    public async Task<IReadOnlyList<Disk>> ListAsync(CancellationToken cancellationToken) =>
        new BlockDeviceReport(await this._source.ReadAsync(cancellationToken)).Disks(this._options.MediumMount);

    #endregion
}
