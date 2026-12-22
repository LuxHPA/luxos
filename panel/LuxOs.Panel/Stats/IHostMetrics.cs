namespace LuxOs.Panel.Stats;

/// <summary>
/// The readings of the host
/// </summary>
public interface IHostMetrics
{
    #region Methods

    /// <summary>
    /// Reads the host; the use of the processors is measured from the previous reading
    /// </summary>
    /// <returns>The reading</returns>
    HostReading Read();

    #endregion
}
