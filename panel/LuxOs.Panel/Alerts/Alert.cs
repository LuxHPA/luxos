namespace LuxOs.Panel.Alerts;

/// <summary>
/// An alert of the panel: a fault of the system or the outcome of an operation
/// </summary>
/// <param name="Id">Its identity</param>
/// <param name="Time">When it was raised</param>
/// <param name="Severity">How serious it is</param>
/// <param name="Code">What happened, the key of its text in the texts of the panel</param>
/// <param name="Values">The values of its text, in order</param>
/// <param name="Dismissible">Whether the user can dismiss it: an outcome can, a fault stays until its cause is gone</param>
public sealed record Alert(Guid Id, DateTimeOffset Time, AlertSeverity Severity, AlertCode Code, IReadOnlyList<string> Values, bool Dismissible);

/// <summary>
/// How serious an alert is
/// </summary>
public enum AlertSeverity
{
    /// <summary>
    /// A fault that puts the system or its data at risk
    /// </summary>
    Fault,

    /// <summary>
    /// Something failed
    /// </summary>
    Failure,

    /// <summary>
    /// Something completed
    /// </summary>
    Success,
}

/// <summary>
/// What an alert says
/// </summary>
public enum AlertCode
{
    /// <summary>
    /// A service moved to a version: the service, by its identity in the catalog or as Lux or Lux OS, the version
    /// </summary>
    UpdateSucceeded,

    /// <summary>
    /// A service did not move to a version: the service, by its identity in the catalog or as Lux or Lux OS, the
    /// version, the error
    /// </summary>
    UpdateFailed,

    /// <summary>
    /// An archive lost its redundancy: the archive
    /// </summary>
    ArchiveUnprotected,

    /// <summary>
    /// An archive no longer opens: the archive
    /// </summary>
    ArchiveFaulted,

    /// <summary>
    /// A disk reports a SMART problem: the disk
    /// </summary>
    DiskHealth,

    /// <summary>
    /// A disk is hotter than it works at: the disk, the temperature
    /// </summary>
    DiskHot,

    /// <summary>
    /// A scrub found errors: the archive, the errors
    /// </summary>
    ScrubErrors,

    /// <summary>
    /// A scrub repaired data a disk returned wrong: the archive, the amount repaired
    /// </summary>
    ScrubRepaired,

    /// <summary>
    /// A backup completed: the destination
    /// </summary>
    BackupSucceeded,

    /// <summary>
    /// A backup failed: the destination, the error
    /// </summary>
    BackupFailed,
}
