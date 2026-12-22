using Docker.DotNet.Models;
using LuxOs.Panel.Catalog;

namespace LuxOs.Panel.Containers;

/// <summary>
/// The life of the container of a service: installed from an image tag, replaced by another tag, removed with its image
/// and, on request, with its data
/// </summary>
public sealed class ContainerServices
{
    #region Constants

    /// <summary>
    /// The suffix of the name a replaced container keeps until its successor runs
    /// </summary>
    private const string PreviousSuffix = "-previous";

    #endregion

    #region Fields

    /// <summary>
    /// The Docker Engine of the host
    /// </summary>
    private readonly DockerHost _docker;

    #endregion

    #region Constructor

    /// <summary>
    /// Creates the services
    /// </summary>
    /// <param name="docker">The Docker Engine of the host</param>
    public ContainerServices(DockerHost docker)
    {
        this._docker = docker;
    }

    #endregion

    #region Public methods

    /// <summary>
    /// The tag of the image the container of a service runs
    /// </summary>
    /// <param name="blueprint">The container of the service</param>
    /// <param name="cancellation">Cancels the request</param>
    /// <returns>The tag, or <see langword="null"/> when the service has no container</returns>
    public async Task<string?> InstalledTagAsync(ContainerBlueprint blueprint, CancellationToken cancellation)
    {
        ContainerInspectResponse? container = await this._docker.InspectAsync(blueprint.ContainerName, cancellation);
        return container is null ? null : TagOf(container.Config!.Image);
    }

    /// <summary>
    /// Installs a service: its data folders, its image and its running container
    /// </summary>
    /// <param name="service">The service</param>
    /// <param name="blueprint">Its container</param>
    /// <param name="tag">The tag of the image</param>
    /// <param name="cancellation">Cancels the installation</param>
    /// <returns>A task that completes when the container runs</returns>
    public async Task InstallAsync(ServiceId service, ContainerBlueprint blueprint, string tag, CancellationToken cancellation)
    {
        blueprint.Prepare();
        await this._docker.PullAsync(blueprint.Repository, tag, cancellation);
        await this._docker.RunAsync(blueprint.Parameters(service, tag), cancellation);
    }

    /// <summary>
    /// Moves a service to another tag of its image, keeping its data
    /// </summary>
    /// <param name="service">The service</param>
    /// <param name="blueprint">Its container</param>
    /// <param name="tag">The tag of the image</param>
    /// <param name="cancellation">Cancels the update</param>
    /// <returns>A task that completes when the new container runs</returns>
    public async Task UpdateAsync(ServiceId service, ContainerBlueprint blueprint, string tag, CancellationToken cancellation)
    {
        blueprint.Prepare();
        await this._docker.PullAsync(blueprint.Repository, tag, cancellation);
        await this.ReplaceAsync(blueprint.ContainerName, blueprint.Parameters(service, tag), cancellation);
    }

    /// <summary>
    /// Replaces a container by a new one with the same name: the old one stops and steps aside, and comes back if the
    /// new one does not start; once the new one runs, the old one goes with its image
    /// </summary>
    /// <param name="name">The name of the container</param>
    /// <param name="next">The settings of the new container, with the same name</param>
    /// <param name="cancellation">Cancels the requests</param>
    /// <returns>A task that completes when the new container runs</returns>
    public async Task ReplaceAsync(string name, CreateContainerParameters next, CancellationToken cancellation)
    {
        ContainerInspectResponse old = await this._docker.InspectAsync(name, cancellation)
            ?? throw new InvalidOperationException($"no container {name}");
        await this._docker.StopAsync(old.ID, cancellation);
        await this._docker.RenameAsync(old.ID, name + PreviousSuffix, cancellation);
        try
        {
            await this._docker.RunAsync(next, cancellation);
        }
        catch
        {
            if (await this._docker.InspectAsync(name, CancellationToken.None) is ContainerInspectResponse failed)
                await this._docker.RemoveAsync(failed.ID, CancellationToken.None);
            await this._docker.RenameAsync(old.ID, name, CancellationToken.None);
            await this._docker.StartAsync(old.ID, CancellationToken.None);
            throw;
        }
        await this._docker.RemoveAsync(old.ID, cancellation);
        await this._docker.RemoveImageAsync(old.Image, cancellation);
    }

    /// <summary>
    /// Uninstalls a service: its container and its image, and its data when asked; the music is never part of it
    /// </summary>
    /// <param name="blueprint">The container of the service</param>
    /// <param name="deleteData">Whether the data folder of the service goes too</param>
    /// <param name="cancellation">Cancels the requests</param>
    /// <returns>A task that completes when the service is gone</returns>
    public async Task UninstallAsync(ContainerBlueprint blueprint, bool deleteData, CancellationToken cancellation)
    {
        ContainerInspectResponse container = await this._docker.InspectAsync(blueprint.ContainerName, cancellation)
            ?? throw new InvalidOperationException($"no container {blueprint.ContainerName}");
        await this._docker.RemoveAsync(container.ID, cancellation);
        await this._docker.RemoveImageAsync(container.Image, cancellation);
        if (deleteData && Directory.Exists(blueprint.DataFolder))
            Directory.Delete(blueprint.DataFolder, true);
    }

    /// <summary>
    /// The tag of an image reference, as <c>0.4.0</c> of <c>ghcr.io/luxhpa/luxdsp:0.4.0</c>
    /// </summary>
    /// <param name="image">The reference</param>
    /// <returns>The tag; <c>latest</c> for a reference without one</returns>
    internal static string TagOf(string image)
    {
        int colon = image.LastIndexOf(':');
        return colon > image.LastIndexOf('/') ? image[(colon + 1)..] : "latest";
    }

    #endregion
}
