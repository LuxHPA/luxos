namespace LuxOs.Installer.Installation;

/// <summary>
/// Receives the progress of an installation
/// </summary>
public interface IInstallProgress
{
    /// <summary>
    /// A step advanced; the steps before it are done
    /// </summary>
    /// <param name="step">The step</param>
    /// <param name="share">The share of the step done, 0 to 1</param>
    void Report(InstallStep step, double share);
}
