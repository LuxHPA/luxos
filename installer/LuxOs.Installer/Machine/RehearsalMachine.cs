namespace LuxOs.Installer.Machine;

/// <summary>
/// The machine of a development run, which is never restarted
/// </summary>
public sealed class RehearsalMachine : IMachine
{
    #region Public methods

    /// <inheritdoc />
    public Task RestartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    #endregion
}
