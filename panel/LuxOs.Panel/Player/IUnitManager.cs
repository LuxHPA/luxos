namespace LuxOs.Panel.Player;

/// <summary>
/// The service manager of the host, which runs the native services: systemd on the appliance
/// </summary>
public interface IUnitManager
{
    #region Methods

    /// <summary>
    /// The state of a unit
    /// </summary>
    /// <param name="unit">The unit, as <c>luxplayer.service</c></param>
    /// <returns>The state</returns>
    Task<UnitState> StateAsync(string unit);

    /// <summary>
    /// Starts a unit, or restarts it when it runs
    /// </summary>
    /// <param name="unit">The unit</param>
    /// <returns>A task that completes when the manager took the request</returns>
    Task RestartAsync(string unit);

    /// <summary>
    /// Stops a unit
    /// </summary>
    /// <param name="unit">The unit</param>
    /// <returns>A task that completes when the manager took the request</returns>
    Task StopAsync(string unit);

    /// <summary>
    /// Reads the unit files again, as after one was written
    /// </summary>
    /// <returns>A task that completes when the manager read them</returns>
    Task ReloadAsync();

    /// <summary>
    /// Makes a unit start at every boot, by the targets of its install section
    /// </summary>
    /// <param name="unit">The unit</param>
    /// <returns>A task that completes when the unit is enabled</returns>
    Task EnableAsync(string unit);

    /// <summary>
    /// Makes a unit no longer start at boot
    /// </summary>
    /// <param name="unit">The unit</param>
    /// <returns>A task that completes when the unit is disabled</returns>
    Task DisableAsync(string unit);

    /// <summary>
    /// The resources a unit used so far
    /// </summary>
    /// <param name="unit">The unit</param>
    /// <returns>The usage, or <see langword="null"/> when the unit does not run</returns>
    Task<UnitUsage?> UsageAsync(string unit);

    #endregion
}

/// <summary>
/// The state of a unit
/// </summary>
public enum UnitState
{
    /// <summary>
    /// The unit runs
    /// </summary>
    Active,

    /// <summary>
    /// The unit is starting or stopping
    /// </summary>
    Changing,

    /// <summary>
    /// The unit does not run
    /// </summary>
    Inactive,

    /// <summary>
    /// The unit stopped on an error
    /// </summary>
    Failed,

    /// <summary>
    /// The host has no service manager the panel reaches
    /// </summary>
    Unmanaged,
}

/// <summary>
/// The resources a unit used
/// </summary>
/// <param name="CpuTime">The processor time since the unit started</param>
/// <param name="MemoryBytes">The memory it holds now, or <see langword="null"/> when the manager does not count it</param>
public sealed record UnitUsage(TimeSpan CpuTime, long? MemoryBytes);
