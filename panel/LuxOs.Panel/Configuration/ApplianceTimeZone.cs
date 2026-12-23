using LuxOs.Panel.HostSystem;
using LuxOs.Panel.Setup;
using Microsoft.Extensions.Options;

namespace LuxOs.Panel.Configuration;

/// <summary>
/// The time zone of the appliance: the one of the host, the one the panel shows its times in and the one the media
/// servers it installs get, kept in the configuration of the appliance
/// </summary>
/// <param name="identity">The name and time zone of the host</param>
/// <param name="store">The configuration of the appliance</param>
/// <param name="options">The settings of the panel</param>
public sealed class ApplianceTimeZone(IHostIdentity identity, ApplianceStore store, IOptions<PanelOptions> options)
{
    #region Public methods

    /// <summary>
    /// The time zones the host knows
    /// </summary>
    /// <param name="cancellation">Cancels the request</param>
    /// <returns>Their IANA names, in order</returns>
    public Task<IReadOnlyList<string>> ZonesAsync(CancellationToken cancellation) => identity.TimeZonesAsync(cancellation);

    /// <summary>
    /// Gives the appliance a time zone
    /// </summary>
    /// <param name="zone">The zone, by its IANA name</param>
    /// <param name="cancellation">Cancels the request to the host</param>
    /// <returns>A task that completes when the host, the panel and the configuration have the zone</returns>
    public async Task SetAsync(string zone, CancellationToken cancellation)
    {
        await identity.SetTimeZoneAsync(zone, cancellation);
        options.Value.TimeZone = zone;
        HostClock.Follow(zone);
        await store.UpdateAsync(settings => settings with { TimeZone = zone });
    }

    #endregion

    #region Properties

    /// <summary>
    /// The time zone of the appliance, by its IANA name
    /// </summary>
    public string Current => options.Value.TimeZone;

    #endregion
}
