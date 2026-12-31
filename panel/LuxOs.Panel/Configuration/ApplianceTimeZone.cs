using LuxOs.Panel.Catalog;
using LuxOs.Panel.Containers;
using LuxOs.Panel.HostSystem;
using LuxOs.Panel.Operations;
using LuxOs.Panel.Setup;
using Microsoft.Extensions.Options;

namespace LuxOs.Panel.Configuration;

/// <summary>
/// The time zone of the appliance: the one of the host, the one the panel shows its times in and the one of the
/// media servers, kept in the configuration of the appliance
/// </summary>
/// <param name="identity">The name and time zone of the host</param>
/// <param name="store">The configuration of the appliance</param>
/// <param name="options">The settings of the panel</param>
/// <param name="catalog">The catalog of the services</param>
/// <param name="containers">The containers of the services</param>
/// <param name="operations">The operations on the services</param>
public sealed class ApplianceTimeZone(
    IHostIdentity identity,
    ApplianceStore store,
    IOptions<PanelOptions> options,
    ServiceCatalog catalog,
    ContainerServices containers,
    ServiceOperations operations)
{
    #region Public methods

    /// <summary>
    /// The time zones the host knows
    /// </summary>
    /// <param name="cancellation">Cancels the request</param>
    /// <returns>Their IANA names, in order</returns>
    public Task<IReadOnlyList<string>> ZonesAsync(CancellationToken cancellation) => identity.TimeZonesAsync(cancellation);

    /// <summary>
    /// Gives the appliance a time zone, with no operation on the services next to it. A change that fails leaves the
    /// panel in the zone it had, to be made again
    /// </summary>
    /// <param name="zone">The zone, by its IANA name</param>
    /// <param name="cancellation">Cancels the requests</param>
    /// <returns>A task that completes when the host, the media server, the panel and its data have the zone</returns>
    public Task SetAsync(string zone, CancellationToken cancellation) => operations.ExclusiveAsync(async () =>
    {
        await identity.SetTimeZoneAsync(zone, cancellation);
        string previous = this.Current;
        options.Value.TimeZone = zone;
        try
        {
            await this.GiveToMediaServersAsync(cancellation);
        }
        catch
        {
            options.Value.TimeZone = previous;
            throw;
        }
        HostClock.Follow(zone);
        await store.UpdateAsync(settings => settings with { TimeZone = zone });
    });

    #endregion

    #region Private methods

    /// <summary>
    /// Creates again the containers of the media servers that have another time zone, which they get only when created
    /// </summary>
    /// <param name="cancellation">Cancels the requests</param>
    /// <returns>A task that completes when the new containers run</returns>
    private async Task GiveToMediaServersAsync(CancellationToken cancellation)
    {
        foreach (CatalogEntry entry in catalog.Entries)
        {
            if (entry.Container is MediaServerBlueprint server
                && await containers.VariablesAsync(server, cancellation) is IList<string> variables
                && !server.HasTimeZone(variables))
                await containers.ReconfigureAsync(entry.Id, server, cancellation);
        }
    }

    #endregion

    #region Properties

    /// <summary>
    /// The time zone of the appliance, by its IANA name
    /// </summary>
    public string Current => options.Value.TimeZone;

    #endregion
}
