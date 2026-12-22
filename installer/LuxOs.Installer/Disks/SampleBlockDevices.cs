namespace LuxOs.Installer.Disks;

/// <summary>
/// The block devices of a development run, from a file in the lsblk format
/// </summary>
public sealed class SampleBlockDevices : IBlockDeviceSource
{
    #region Fields

    /// <summary>
    /// The file
    /// </summary>
    private readonly string _path;

    #endregion

    #region Constructor

    /// <summary>
    /// Creates the source
    /// </summary>
    /// <param name="path">The file, in the lsblk format</param>
    public SampleBlockDevices(string path)
    {
        this._path = path;
    }

    #endregion

    #region Public methods

    /// <inheritdoc />
    public Task<string> ReadAsync(CancellationToken cancellationToken) => File.ReadAllTextAsync(this._path, cancellationToken);

    #endregion
}
