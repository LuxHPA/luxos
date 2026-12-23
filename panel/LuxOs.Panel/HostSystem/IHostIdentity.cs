namespace LuxOs.Panel.HostSystem;

/// <summary>
/// The name of the host on the network and its time zone
/// </summary>
public interface IHostIdentity
{
    #region Methods

    /// <summary>
    /// Gives the host a name, which it also announces on the network as <c>&lt;name&gt;.local</c>
    /// </summary>
    /// <param name="hostName">The name, a valid host name</param>
    /// <param name="cancellation">Cancels the request</param>
    /// <returns>A task that completes when the host has the name</returns>
    Task SetHostNameAsync(string hostName, CancellationToken cancellation);

    /// <summary>
    /// Sets the time zone of the host
    /// </summary>
    /// <param name="timeZone">The zone, by its IANA name as <c>Europe/Rome</c></param>
    /// <param name="cancellation">Cancels the request</param>
    /// <returns>A task that completes when the host keeps the zone</returns>
    Task SetTimeZoneAsync(string timeZone, CancellationToken cancellation);

    /// <summary>
    /// The time zones the host knows
    /// </summary>
    /// <param name="cancellation">Cancels the request</param>
    /// <returns>Their IANA names, in order</returns>
    Task<IReadOnlyList<string>> TimeZonesAsync(CancellationToken cancellation);

    #endregion
}
