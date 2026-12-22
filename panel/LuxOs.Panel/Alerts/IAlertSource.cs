namespace LuxOs.Panel.Alerts;

/// <summary>
/// A part of the system that raises faults, as the archives, the disks or the backups; the panel shows its alerts as
/// long as the source reports them
/// </summary>
public interface IAlertSource
{
    #region Methods

    /// <summary>
    /// The alerts in force
    /// </summary>
    /// <param name="cancellation">Cancels the reading</param>
    /// <returns>The alerts</returns>
    Task<IReadOnlyList<Alert>> ReadAsync(CancellationToken cancellation);

    #endregion
}
