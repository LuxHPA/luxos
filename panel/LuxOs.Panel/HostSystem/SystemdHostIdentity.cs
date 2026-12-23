using Tmds.DBus.Protocol;

namespace LuxOs.Panel.HostSystem;

/// <summary>
/// The name and the time zone of the host through systemd-hostnamed and systemd-timedated, which keep them across
/// restarts, and Avahi, which announces the name on the network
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
    /// The service of Avahi, at the root of its objects
    /// </summary>
    private const string AvahiService = "org.freedesktop.Avahi";

    /// <summary>
    /// The interface of the server of Avahi
    /// </summary>
    private const string AvahiServer = "org.freedesktop.Avahi.Server";

    /// <summary>
    /// The error of Avahi when it announces the name already
    /// </summary>
    private const string AvahiUnchanged = "org.freedesktop.Avahi.NoChangeError";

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

        // Avahi reads the name of the host when it starts only: the name on the network follows at once from here
        try
        {
            await bus.CallAsync(new BusCall(AvahiService, "/", AvahiServer, "SetHostName"), "s", (ref MessageWriter writer) => writer.WriteString(hostName));
        }
        catch (DBusErrorReplyException error) when (error.ErrorName == AvahiUnchanged)
        {
        }
    }

    /// <inheritdoc />
    public Task SetTimeZoneAsync(string timeZone, CancellationToken cancellation) =>
        bus.CallAsync(new BusCall(TimeService, TimePath, TimeService, "SetTimezone"), "sb", (ref MessageWriter writer) =>
        {
            writer.WriteString(timeZone);
            writer.WriteBool(false);
        });

    /// <inheritdoc />
    public Task<IReadOnlyList<string>> TimeZonesAsync(CancellationToken cancellation) =>
        bus.CallAsync(
            new BusCall(TimeService, TimePath, TimeService, "ListTimezones"),
            string.Empty,
            static (ref MessageWriter _) => { },
            static (Message reply, object? _) => (IReadOnlyList<string>)reply.GetBodyReader().ReadArrayOfString());

    #endregion
}
