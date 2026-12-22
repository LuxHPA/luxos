using Tmds.DBus.Protocol;

namespace LuxOs.Panel.Player;

/// <summary>
/// systemd, reached on the shared connection to the system bus of the host
/// </summary>
public sealed class SystemdUnitManager : IUnitManager
{
    #region Constants

    /// <summary>
    /// The bus name of systemd
    /// </summary>
    private const string Destination = "org.freedesktop.systemd1";

    /// <summary>
    /// The object of the manager
    /// </summary>
    private const string ManagerPath = "/org/freedesktop/systemd1";

    /// <summary>
    /// The interface of the manager
    /// </summary>
    private const string ManagerInterface = "org.freedesktop.systemd1.Manager";

    #endregion

    #region Public methods

    /// <inheritdoc />
    public async Task<UnitState> StateAsync(string unit)
    {
        string state = (await PropertyAsync(unit, "org.freedesktop.systemd1.Unit", "ActiveState")).GetString();
        return state switch
        {
            "active" or "reloading" or "refreshing" => UnitState.Active,
            "activating" or "deactivating" => UnitState.Changing,
            "failed" => UnitState.Failed,
            _ => UnitState.Inactive,
        };
    }

    /// <inheritdoc />
    public Task RestartAsync(string unit) => JobAsync("RestartUnit", unit);

    /// <inheritdoc />
    public Task StopAsync(string unit) => JobAsync("StopUnit", unit);

    /// <inheritdoc />
    public async Task ReloadAsync()
    {
        DBusConnection connection = DBusConnection.System;
        MessageBuffer message;
        using (MessageWriter writer = connection.GetMessageWriter())
        {
            writer.WriteMethodCallHeader(Destination, ManagerPath, ManagerInterface, "Reload");
            message = writer.CreateMessage();
        }
        await connection.CallMethodAsync(message);
    }

    /// <inheritdoc />
    public async Task EnableAsync(string unit)
    {
        DBusConnection connection = DBusConnection.System;
        MessageBuffer message;
        using (MessageWriter writer = connection.GetMessageWriter())
        {
            // The unit enabled for every boot, replacing the links of an earlier enabling
            writer.WriteMethodCallHeader(Destination, ManagerPath, ManagerInterface, "EnableUnitFiles", "asbb");
            writer.WriteArray(new string[] { unit });
            writer.WriteBool(false);
            writer.WriteBool(true);
            message = writer.CreateMessage();
        }
        await connection.CallMethodAsync(message);
        await this.ReloadAsync();
    }

    /// <inheritdoc />
    public async Task DisableAsync(string unit)
    {
        DBusConnection connection = DBusConnection.System;
        MessageBuffer message;
        using (MessageWriter writer = connection.GetMessageWriter())
        {
            writer.WriteMethodCallHeader(Destination, ManagerPath, ManagerInterface, "DisableUnitFiles", "asb");
            writer.WriteArray(new string[] { unit });
            writer.WriteBool(false);
            message = writer.CreateMessage();
        }
        await connection.CallMethodAsync(message);
        await this.ReloadAsync();
    }

    /// <inheritdoc />
    public async Task<UnitUsage?> UsageAsync(string unit)
    {
        if (await this.StateAsync(unit) != UnitState.Active)
            return null;

        ulong cpu = (await PropertyAsync(unit, "org.freedesktop.systemd1.Service", "CPUUsageNSec")).GetUInt64();
        ulong memory = (await PropertyAsync(unit, "org.freedesktop.systemd1.Service", "MemoryCurrent")).GetUInt64();
        // systemd answers the highest value for what it does not count
        return new UnitUsage(
            TimeSpan.FromMicroseconds(cpu == ulong.MaxValue ? 0 : cpu / 1000),
            memory == ulong.MaxValue ? null : (long)memory);
    }

    #endregion

    #region Private methods

    /// <summary>
    /// Queues a job of the manager on a unit, replacing a job queued on it
    /// </summary>
    /// <param name="method">The method of the manager, as <c>RestartUnit</c></param>
    /// <param name="unit">The unit</param>
    /// <returns>A task that completes when the job is queued</returns>
    private static async Task JobAsync(string method, string unit)
    {
        DBusConnection connection = DBusConnection.System;
        MessageBuffer message;
        using (MessageWriter writer = connection.GetMessageWriter())
        {
            writer.WriteMethodCallHeader(Destination, ManagerPath, ManagerInterface, method, "ss");
            writer.WriteString(unit);
            writer.WriteString("replace");
            message = writer.CreateMessage();
        }
        await connection.CallMethodAsync(message, static (Message reply, object? _) => reply.GetBodyReader().ReadObjectPathAsString());
    }

    /// <summary>
    /// A property of a unit, loaded by systemd if needed
    /// </summary>
    /// <param name="unit">The unit</param>
    /// <param name="interfaceName">The interface of the property</param>
    /// <param name="property">The property</param>
    /// <returns>The value</returns>
    private static async Task<VariantValue> PropertyAsync(string unit, string interfaceName, string property)
    {
        DBusConnection connection = DBusConnection.System;
        MessageBuffer load;
        using (MessageWriter writer = connection.GetMessageWriter())
        {
            writer.WriteMethodCallHeader(Destination, ManagerPath, ManagerInterface, "LoadUnit", "s");
            writer.WriteString(unit);
            load = writer.CreateMessage();
        }
        string path = await connection.CallMethodAsync(load, static (Message reply, object? _) => reply.GetBodyReader().ReadObjectPathAsString());

        MessageBuffer get;
        using (MessageWriter writer = connection.GetMessageWriter())
        {
            writer.WriteMethodCallHeader(Destination, path, "org.freedesktop.DBus.Properties", "Get", "ss");
            writer.WriteString(interfaceName);
            writer.WriteString(property);
            get = writer.CreateMessage();
        }
        return await connection.CallMethodAsync(get, static (Message reply, object? _) => reply.GetBodyReader().ReadVariantValue());
    }

    #endregion
}
