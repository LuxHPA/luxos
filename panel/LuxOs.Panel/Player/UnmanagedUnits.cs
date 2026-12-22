namespace LuxOs.Panel.Player;

/// <summary>
/// A host without systemd, as the development machine: the units are not managed, and the panel says so
/// </summary>
public sealed class UnmanagedUnits : IUnitManager
{
    #region Public methods

    /// <inheritdoc />
    public Task<UnitState> StateAsync(string unit) => Task.FromResult(UnitState.Unmanaged);

    /// <inheritdoc />
    public Task RestartAsync(string unit) => Task.CompletedTask;

    /// <inheritdoc />
    public Task StopAsync(string unit) => Task.CompletedTask;

    /// <inheritdoc />
    public Task ReloadAsync() => Task.CompletedTask;

    /// <inheritdoc />
    public Task EnableAsync(string unit) => Task.CompletedTask;

    /// <inheritdoc />
    public Task DisableAsync(string unit) => Task.CompletedTask;

    /// <inheritdoc />
    public Task<UnitUsage?> UsageAsync(string unit) => Task.FromResult<UnitUsage?>(null);

    #endregion
}
