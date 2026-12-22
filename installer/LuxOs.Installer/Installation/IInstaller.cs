using LuxOs.Installer.Disks;

namespace LuxOs.Installer.Installation;

/// <summary>
/// Installs Lux OS on a disk
/// </summary>
public interface IInstaller
{
    /// <summary>
    /// Wipes a disk and installs Lux OS on it
    /// </summary>
    /// <param name="disk">The disk</param>
    /// <param name="progress">Receives the progress, step by step</param>
    /// <param name="cancellationToken">Stops the installation</param>
    /// <returns>A task that completes when Lux OS is installed</returns>
    Task InstallAsync(Disk disk, IInstallProgress progress, CancellationToken cancellationToken);
}
