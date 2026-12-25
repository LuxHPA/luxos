using LuxOs.Panel.Catalog;
using LuxOs.Panel.Containers;

namespace LuxOs.Panel.Operations;

/// <summary>
/// Ends at the start of the panel the replacements of containers a power cut interrupted, and starts Caddy when the
/// renewal of its certificate left it stopped. The container of the panel is left out: its replacement can still be
/// running while the new panel starts
/// </summary>
/// <param name="catalog">The catalog of the services</param>
/// <param name="containers">The containers of the services</param>
/// <param name="docker">The Docker Engine</param>
/// <param name="operations">The operations on the services</param>
/// <param name="log">The log of the panel</param>
public sealed class InterruptedUpdates(ServiceCatalog catalog, ContainerServices containers, DockerHost docker, ServiceOperations operations, ILogger<InterruptedUpdates> log) : BackgroundService
{
    #region Protected methods

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (operations.Busy)
            await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
        try
        {
            await operations.ExclusiveAsync(async () =>
            {
                foreach (CatalogEntry entry in catalog.Entries.Where(entry => entry.Container is not null))
                    await containers.RecoverAsync(entry.Container!.ContainerName, stoppingToken);
                if (await docker.InspectAsync(catalog[ServiceId.Caddy].Container!.ContainerName, stoppingToken) is { State.Status: "exited" } caddy)
                    await docker.StartAsync(caddy.ID, stoppingToken);
            });
        }
        catch (Exception error)
        {
            log.LogWarning(error, "The interrupted updates of the services were not checked");
        }
    }

    #endregion
}
