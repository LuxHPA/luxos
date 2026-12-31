using LuxOs.Panel.Catalog;
using LuxOs.Panel.Containers;
using LuxOs.Panel.RemoteAccess;

namespace LuxOs.Panel.Operations;

/// <summary>
/// Ends at the start of the panel the replacements of containers a power cut interrupted, and starts Caddy when the
/// renewal of its certificate left it stopped; then takes down the site Caddy still has while the remote access is off.
/// The container of the panel is left out: its replacement can still be running while the new panel starts
/// </summary>
/// <param name="catalog">The catalog of the services</param>
/// <param name="containers">The containers of the services</param>
/// <param name="docker">The Docker Engine</param>
/// <param name="operations">The operations on the services</param>
/// <param name="remote">The remote access</param>
/// <param name="log">The log of the panel</param>
public sealed class InterruptedUpdates(
    ServiceCatalog catalog,
    ContainerServices containers,
    DockerHost docker,
    ServiceOperations operations,
    RemoteAccessService remote,
    ILogger<InterruptedUpdates> log) : BackgroundService
{
    #region Protected methods

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await this.RunAsync("the check of the interrupted updates", () => operations.ExclusiveAsync(async () =>
        {
            foreach (CatalogEntry entry in catalog.Entries.Where(entry => entry.Container is not null))
                await containers.RecoverAsync(entry.Container!.ContainerName, stoppingToken);
            string name = catalog[ServiceId.Caddy].Container!.ContainerName;
            if (await docker.InspectAsync(name, stoppingToken) is { State.Status: "exited" } caddy)
                await docker.StartAsync(caddy.ID, stoppingToken);
        }), stoppingToken);
        await this.RunAsync("the removal of the site of the remote access", remote.RemoveSiteLeftAsync, stoppingToken);
    }

    #endregion

    #region Private methods

    /// <summary>
    /// Runs a work once no operation runs; the panel goes on when it fails
    /// </summary>
    /// <param name="name">What it does, for the log</param>
    /// <param name="work">The work</param>
    /// <param name="cancellation">Cancels the wait</param>
    /// <returns>A task that completes when the work ends</returns>
    private async Task RunAsync(string name, Func<Task> work, CancellationToken cancellation)
    {
        while (operations.Busy)
            await Task.Delay(TimeSpan.FromSeconds(5), cancellation);
        try
        {
            await work();
        }
        catch (Exception error)
        {
            log.LogWarning(error, "At the start of the panel {Work} failed", name);
        }
    }

    #endregion
}
