using LuxOs.Panel.Catalog;
using LuxOs.Panel.Containers;

namespace LuxOs.Panel.Operations;

/// <summary>
/// Ends at the start of the panel the replacements of containers a power cut interrupted. The container of the panel is
/// left out: its replacement can still be running while the new panel starts
/// </summary>
/// <param name="catalog">The catalog of the services</param>
/// <param name="containers">The containers of the services</param>
/// <param name="operations">The operations on the services</param>
/// <param name="log">The log of the panel</param>
public sealed class InterruptedUpdates(ServiceCatalog catalog, ContainerServices containers, ServiceOperations operations, ILogger<InterruptedUpdates> log) : BackgroundService
{
    #region Protected methods

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await operations.ExclusiveAsync(async () =>
            {
                foreach (CatalogEntry entry in catalog.Entries.Where(entry => entry.Container is not null))
                    await containers.RecoverAsync(entry.Container!.ContainerName, stoppingToken);
            });
        }
        catch (Exception error)
        {
            log.LogWarning(error, "The interrupted updates of the services were not checked");
        }
    }

    #endregion
}
