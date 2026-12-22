using LuxOs.Installer.Disks;

namespace LuxOs.Installer.Installation;

/// <summary>
/// The installation of a development run: the steps advance in time without touching any disk
/// </summary>
public sealed class RehearsalInstaller : IInstaller
{
    #region Public methods

    /// <inheritdoc />
    public async Task InstallAsync(Disk disk, IInstallProgress progress, CancellationToken cancellationToken)
    {
        foreach (InstallStep step in Enum.GetValues<InstallStep>())
        {
            int ticks = step is InstallStep.WriteSystem or InstallStep.VerifySystem ? 40 : 6;
            for (int tick = 1; tick <= ticks; tick++)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(150), cancellationToken);
                progress.Report(step, (double)tick / ticks);
            }
        }
    }

    #endregion
}
