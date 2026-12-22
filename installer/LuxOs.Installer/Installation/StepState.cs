namespace LuxOs.Installer.Installation;

/// <summary>
/// Where a step of the installation is
/// </summary>
public enum StepState
{
    /// <summary>
    /// The step has not started
    /// </summary>
    Waiting,

    /// <summary>
    /// The step is running
    /// </summary>
    Running,

    /// <summary>
    /// The step is done
    /// </summary>
    Done,

    /// <summary>
    /// The step failed
    /// </summary>
    Failed,
}
