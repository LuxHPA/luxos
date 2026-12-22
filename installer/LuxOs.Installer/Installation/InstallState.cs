namespace LuxOs.Installer.Installation;

/// <summary>
/// Where the installer is
/// </summary>
public enum InstallState
{
    /// <summary>
    /// The disk is being chosen
    /// </summary>
    Choosing,

    /// <summary>
    /// Lux OS is being installed
    /// </summary>
    Installing,

    /// <summary>
    /// Lux OS is installed; the machine waits to be restarted without the stick
    /// </summary>
    Installed,

    /// <summary>
    /// The installation failed
    /// </summary>
    Failed,

    /// <summary>
    /// The machine is restarting
    /// </summary>
    Restarting,
}
