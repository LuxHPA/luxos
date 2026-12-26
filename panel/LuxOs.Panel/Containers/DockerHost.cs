using System.Net;
using Docker.DotNet;
using Docker.DotNet.Models;
using LuxOs.Panel.Catalog;
using LuxOs.Panel.Configuration;
using Microsoft.Extensions.Options;

namespace LuxOs.Panel.Containers;

/// <summary>
/// The Docker Engine of the host, through its API
/// </summary>
public sealed class DockerHost : IDisposable
{
    #region Fields

    /// <summary>
    /// The client of the API
    /// </summary>
    private readonly DockerClient _client;

    #endregion

    #region Constructor

    /// <summary>
    /// Creates the client
    /// </summary>
    /// <param name="options">The settings of the panel, with the address of the API</param>
    public DockerHost(IOptions<PanelOptions> options)
    {
        this._client = new DockerClientBuilder().WithEndpoint(new Uri(options.Value.DockerEndpoint)).Build();
    }

    #endregion

    #region Public methods

    /// <summary>
    /// The containers of the catalog services, by service
    /// </summary>
    /// <param name="cancellation">Cancels the request</param>
    /// <returns>The containers, running or not</returns>
    public async Task<IReadOnlyDictionary<ServiceId, ContainerListResponse>> ServiceContainersAsync(CancellationToken cancellation)
    {
        IList<ContainerListResponse> containers = await this._client.Containers.ListContainersAsync(
            new ContainersListParameters
            {
                All = true,
                Filters = new Dictionary<string, IDictionary<string, bool>> { ["label"] = new Dictionary<string, bool> { [ContainerBlueprint.ServiceLabel] = true } },
            },
            cancellation);
        Dictionary<ServiceId, ContainerListResponse> services = [];
        foreach (ContainerListResponse container in containers)
        {
            if (Enum.TryParse(container.Labels?[ContainerBlueprint.ServiceLabel], out ServiceId service))
                services[service] = container;
        }
        return services;
    }

    /// <summary>
    /// A container by name
    /// </summary>
    /// <param name="name">The name of the container</param>
    /// <param name="cancellation">Cancels the request</param>
    /// <returns>The container, or <see langword="null"/> when there is none by that name</returns>
    public async Task<ContainerInspectResponse?> InspectAsync(string name, CancellationToken cancellation)
    {
        try
        {
            return await this._client.Containers.InspectContainerAsync(name, cancellation);
        }
        catch (DockerContainerNotFoundException)
        {
            return null;
        }
    }

    /// <summary>
    /// Pulls an image from its registry
    /// </summary>
    /// <param name="repository">The repository</param>
    /// <param name="tag">The tag</param>
    /// <param name="cancellation">Cancels the pull</param>
    /// <returns>A task that completes when the image is on the host</returns>
    /// <exception cref="InvalidOperationException">The registry refused the pull</exception>
    public async Task PullAsync(string repository, string tag, CancellationToken cancellation)
    {
        Reports<JSONMessage> progress = new Reports<JSONMessage>();
        await this._client.Images.CreateImageAsync(new ImagesCreateParameters { FromImage = repository, Tag = tag }, null, progress, cancellation);
        string? error = progress.All.Select(message => message.Error?.Message).FirstOrDefault(message => !string.IsNullOrEmpty(message));
        if (error is not null)
            throw new InvalidOperationException($"pull {repository}:{tag}: {error}");
    }

    /// <summary>
    /// Creates a container and starts it; one that does not start is removed
    /// </summary>
    /// <param name="parameters">The settings of the container</param>
    /// <param name="cancellation">Cancels the requests</param>
    /// <returns>The id of the container</returns>
    public async Task<string> RunAsync(CreateContainerParameters parameters, CancellationToken cancellation)
    {
        CreateContainerResponse created = await this._client.Containers.CreateContainerAsync(parameters, cancellation);
        try
        {
            await this.StartAsync(created.ID, cancellation);
        }
        catch
        {
            await this.RemoveAsync(created.ID, CancellationToken.None);
            throw;
        }
        return created.ID;
    }

    /// <summary>
    /// Starts a container
    /// </summary>
    /// <param name="id">The id or name of the container</param>
    /// <param name="cancellation">Cancels the request</param>
    /// <returns>A task that completes when the container started</returns>
    public Task StartAsync(string id, CancellationToken cancellation) =>
        this._client.Containers.StartContainerAsync(id, new ContainerStartParameters(), cancellation);

    /// <summary>
    /// Stops a container
    /// </summary>
    /// <param name="id">The id or name of the container</param>
    /// <param name="cancellation">Cancels the request</param>
    /// <returns>A task that completes when the container stopped</returns>
    public Task StopAsync(string id, CancellationToken cancellation) =>
        this._client.Containers.StopContainerAsync(id, new ContainerStopParameters(), cancellation);

    /// <summary>
    /// Stops a container and starts it again; one that does not run starts
    /// </summary>
    /// <param name="id">The id or name of the container</param>
    /// <param name="cancellation">Cancels the request</param>
    /// <returns>A task that completes when the container started</returns>
    public Task RestartAsync(string id, CancellationToken cancellation) =>
        this._client.Containers.RestartContainerAsync(id, new ContainerRestartParameters(), cancellation);

    /// <summary>
    /// Stops a container and removes it with its anonymous volumes
    /// </summary>
    /// <param name="id">The id or name of the container</param>
    /// <param name="cancellation">Cancels the requests</param>
    /// <returns>A task that completes when the container is gone</returns>
    public async Task RemoveAsync(string id, CancellationToken cancellation)
    {
        await this.StopAsync(id, cancellation);
        await this._client.Containers.RemoveContainerAsync(id, new ContainerRemoveParameters { RemoveVolumes = true }, cancellation);
    }

    /// <summary>
    /// Renames a container
    /// </summary>
    /// <param name="id">The id or name of the container</param>
    /// <param name="name">The new name</param>
    /// <param name="cancellation">Cancels the request</param>
    /// <returns>A task that completes when the container has the name</returns>
    public Task RenameAsync(string id, string name, CancellationToken cancellation) =>
        this._client.Containers.RenameContainerAsync(id, new ContainerRenameParameters { NewName = name }, cancellation);

    /// <summary>
    /// Removes an image no container uses any more; an image still in use stays
    /// </summary>
    /// <param name="image">The id or reference of the image</param>
    /// <param name="cancellation">Cancels the request</param>
    /// <returns>A task that completes when the image is gone or found in use</returns>
    public async Task RemoveImageAsync(string image, CancellationToken cancellation)
    {
        try
        {
            await this._client.Images.DeleteImageAsync(image, new ImageDeleteParameters(), cancellation);
        }
        catch (DockerApiException error) when (error.StatusCode == HttpStatusCode.Conflict)
        {
            // Another container runs the image
        }
    }

    /// <summary>
    /// One reading of the resources a container uses
    /// </summary>
    /// <param name="id">The id of the container</param>
    /// <param name="cancellation">Cancels the request</param>
    /// <returns>The reading</returns>
    public async Task<ContainerStatsResponse> StatsAsync(string id, CancellationToken cancellation)
    {
        Reports<ContainerStatsResponse> progress = new Reports<ContainerStatsResponse>();
        await this._client.Containers.GetContainerStatsAsync(id, new ContainerStatsParameters { Stream = false, OneShot = true }, progress, cancellation);
        return progress.All.Last();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        this._client.Dispose();
    }

    #endregion

    #region Nested types

    /// <summary>
    /// The reports of an operation of the API, kept as they arrive
    /// </summary>
    /// <typeparam name="T">The type of a report</typeparam>
    private sealed class Reports<T> : IProgress<T>
    {
        /// <summary>
        /// The reports, in order
        /// </summary>
        public List<T> All { get; } = [];

        /// <inheritdoc />
        public void Report(T value) => this.All.Add(value);
    }

    #endregion
}
