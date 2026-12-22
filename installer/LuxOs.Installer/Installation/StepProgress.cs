namespace LuxOs.Installer.Installation;

/// <summary>
/// The progress of a single step, passed on to the progress of the installation as it is reported
/// </summary>
/// <param name="Installation">The progress of the installation</param>
/// <param name="Step">The step</param>
public sealed record StepProgress(IInstallProgress Installation, InstallStep Step) : IProgress<double>
{
    /// <inheritdoc />
    public void Report(double value) => this.Installation.Report(this.Step, value);
}
