namespace LuxOs.Installer.Machine;

/// <summary>
/// The machine the stick runs on
/// </summary>
public interface IMachine
{
    /// <summary>
    /// Restarts the machine
    /// </summary>
    /// <param name="cancellationToken">Stops the request</param>
    /// <returns>A task that completes when the restart is under way</returns>
    Task RestartAsync(CancellationToken cancellationToken);
}
