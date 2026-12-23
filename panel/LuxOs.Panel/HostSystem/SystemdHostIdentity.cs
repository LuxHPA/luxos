using Tmds.DBus.Protocol;

namespace LuxOs.Panel.HostSystem;

/// <summary>
/// The name and the time zone of the host through systemd-hostnamed and systemd-timedated, which keep them across
/// restarts; Avahi announces the name of the host as it changes
/// </summary>
/// <param name="bus">The system bus of the host</param>
public sealed class SystemdHostIdentity(SystemBus bus) : IHostIdentity
{
    #region Constants

    /// <summary>
    /// The service of the host name
    /// </summary>
    private const string HostNameService = "org.freedesktop.hostname1";

    /// <summary>
    /// The object of the host name
    /// </summary>
    private const string HostNamePath = "/org/freedesktop/hostname1";

    /// <summary>
    /// The service of the time zone
    /// </summary>
    private const string TimeService = "org.freedesktop.timedate1";

    /// <summary>
    /// The object of the time zone
    /// </summary>
    private const string TimePath = "/org/freedesktop/timedate1";

    #endregion

    #region Public methods

    /// <inheritdoc />
    public async Task SetHostNameAsync(string hostName, CancellationToken cancellation)
    {
        // The static name is the one kept; the transient name follows it at once, without a restart
        foreach (string method in (string[])["SetStaticHostname", "SetHostname"])
        {
            await bus.CallAsync(new BusCall(HostNameService, HostNamePath, HostNameService, method), "sb", (ref MessageWriter writer) =>
            {
                writer.WriteString(hostName);
                writer.WriteBool(false);
            });
        }
    }

    /// <inheritdoc />
    public Task SetTimeZoneAsync(string timeZone, CancellationToken cancellation) =>
        bus.CallAsync(new BusCall(TimeService, TimePath, TimeService, "SetTimezone"), "sb", (ref MessageWriter writer) =>
        {
            writer.WriteString(timeZone);
            writer.WriteBool(false);
        });

    #endregion
}
