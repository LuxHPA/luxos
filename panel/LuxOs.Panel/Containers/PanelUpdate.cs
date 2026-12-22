using Docker.DotNet.Models;
using LuxOs.Panel.Configuration;
using LuxOs.Panel.Releases;
using Microsoft.Extensions.Options;

namespace LuxOs.Panel.Containers;

/// <summary>
/// The update of the panel by itself. The panel cannot replace the container it runs in, so it pulls the new image and
/// starts a short-lived container of it, which replaces the container of the panel with one of the new image and the
/// same settings, then removes itself. The pages reconnect to the new panel on their own
/// </summary>
public sealed class PanelUpdate
{
    #region Constants

    /// <summary>
    /// The command of the image that replaces the container of the panel: <c>replace &lt;container&gt; &lt;image&gt;</c>
    /// </summary>
    public const string ReplaceCommand = "replace";

    #endregion

    #region Fields

    /// <summary>
    /// The Docker Engine of the host
    /// </summary>
    private readonly DockerHost _docker;

    /// <summary>
    /// The containers of the services
    /// </summary>
    private readonly ContainerServices _containers;

    /// <summary>
    /// The settings of the panel
    /// </summary>
    private readonly PanelOptions _options;

    #endregion

    #region Constructor

    /// <summary>
    /// Creates the update
    /// </summary>
    /// <param name="docker">The Docker Engine of the host</param>
    /// <param name="containers">The containers of the services</param>
    /// <param name="options">The settings of the panel</param>
    public PanelUpdate(DockerHost docker, ContainerServices containers, IOptions<PanelOptions> options)
    {
        this._docker = docker;
        this._containers = containers;
        this._options = options.Value;
    }

    #endregion

    #region Public methods

    /// <summary>
    /// The container the panel runs in
    /// </summary>
    /// <param name="cancellation">Cancels the request</param>
    /// <returns>The container, or <see langword="null"/> when the panel runs outside Docker</returns>
    public Task<ContainerInspectResponse?> ContainerAsync(CancellationToken cancellation) =>
        this._docker.InspectAsync(this._options.PanelContainer, cancellation);

    /// <summary>
    /// Pulls a version of the panel and starts the container that puts it in place of this one
    /// </summary>
    /// <param name="version">The version</param>
    /// <param name="cancellation">Cancels the requests</param>
    /// <returns>A task that completes when the replacement started</returns>
    public async Task StartAsync(SemanticVersion version, CancellationToken cancellation)
    {
        ContainerInspectResponse own = await this.ContainerAsync(cancellation)
            ?? throw new InvalidOperationException("the panel does not run in a container");
        string image = $"{this._options.PanelImage}:{version}";
        await this._docker.PullAsync(this._options.PanelImage, version.ToString(), cancellation);

        // The replacement reaches Docker through the socket the panel has
        string socket = new Uri(this._options.DockerEndpoint).AbsolutePath;
        string socketBind = own.HostConfig!.Binds!.Single(bind => bind.Split(':')[1] == socket);
        await this._docker.RunAsync(
            new CreateContainerParameters
            {
                Name = $"{this._options.PanelContainer}-update",
                Image = image,
                Cmd = [ReplaceCommand, this._options.PanelContainer, image],
                HostConfig = new HostConfig { Binds = [socketBind], AutoRemove = true, NetworkMode = "none" },
            },
            cancellation);
    }

    /// <summary>
    /// Replaces the container of the panel by one of another image with the same settings; this is the work of the
    /// short-lived container
    /// </summary>
    /// <param name="container">The name of the container of the panel</param>
    /// <param name="image">The new image</param>
    /// <param name="cancellation">Cancels the requests</param>
    /// <returns>A task that completes when the new panel runs</returns>
    public async Task ReplaceAsync(string container, string image, CancellationToken cancellation)
    {
        ContainerInspectResponse old = await this._docker.InspectAsync(container, cancellation)
            ?? throw new InvalidOperationException($"no container {container}");
        CreateContainerParameters next = new CreateContainerParameters(old.Config!)
        {
            Name = container,
            Image = image,
            HostConfig = old.HostConfig,
        };
        await this._containers.ReplaceAsync(container, next, cancellation);
    }

    #endregion
}
