using LuxOs.Panel.Configuration;
using Microsoft.Extensions.Options;

namespace LuxOs.Panel.Stats;

/// <summary>
/// The space of the disk of the data of the appliance
/// </summary>
public sealed class DiskSpaces
{
    #region Fields

    /// <summary>
    /// The folder of the data of the appliance
    /// </summary>
    private readonly string _dataRoot;

    #endregion

    #region Constructor

    /// <summary>
    /// Creates the reader
    /// </summary>
    /// <param name="options">The settings of the panel, with the folder of the data</param>
    public DiskSpaces(IOptions<PanelOptions> options)
    {
        this._dataRoot = options.Value.DataRoot;
    }

    #endregion

    #region Public methods

    /// <summary>
    /// Reads the disk of the data
    /// </summary>
    /// <returns>The space of the disk, or <see langword="null"/> when the folder of the data does not exist</returns>
    public DiskReading? Read()
    {
        if (!Directory.Exists(this._dataRoot))
            return null;
        DriveInfo drive = new DriveInfo(this._dataRoot);
        return new DiskReading(drive.TotalSize - drive.AvailableFreeSpace, drive.TotalSize);
    }

    #endregion
}
