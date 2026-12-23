namespace LuxOs.Panel.Stats;

/// <summary>
/// The readings of a host that is not Linux, as the development machine: only the space of the disk of the data
/// </summary>
public sealed class DiskOnlyMetrics : IHostMetrics
{
    #region Fields

    /// <summary>
    /// The space of the disk of the data
    /// </summary>
    private readonly DiskSpaces _disks;

    #endregion

    #region Constructor

    /// <summary>
    /// Creates the reader
    /// </summary>
    /// <param name="disks">The space of the disk of the data</param>
    public DiskOnlyMetrics(DiskSpaces disks)
    {
        this._disks = disks;
    }

    #endregion

    #region Public methods

    /// <inheritdoc />
    public HostReading Read() => new HostReading(null, null, null, this._disks.Read());

    #endregion
}
