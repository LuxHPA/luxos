using Docker.DotNet.Models;
using LuxOs.Panel.Configuration;

namespace LuxOs.Panel.Catalog;

/// <summary>
/// How the panel creates the container of a service: its image, its name, its data on the host and its settings. Every
/// container lies on the host network, restarts with the host unless stopped, and carries the label of its service
/// </summary>
public abstract class ContainerBlueprint
{
    #region Constants

    /// <summary>
    /// The label that marks a container of the panel with its service
    /// </summary>
    public const string ServiceLabel = "io.github.luxhpa.luxos.service";

    #endregion

    #region Constructor

    /// <summary>
    /// Creates the blueprint
    /// </summary>
    /// <param name="options">The settings of the panel</param>
    /// <param name="folder">The folder of the data of the service, under the data root</param>
    protected ContainerBlueprint(PanelOptions options, string folder)
    {
        this.Options = options;
        this.DataFolder = Path.Combine(options.DataRoot, folder);
    }

    #endregion

    #region Public methods

    /// <summary>
    /// The settings of the container of an image of the service
    /// </summary>
    /// <param name="service">The service</param>
    /// <param name="tag">The tag of the image</param>
    /// <returns>The settings</returns>
    public CreateContainerParameters Parameters(ServiceId service, string tag)
    {
        HostConfig host = new HostConfig
        {
            NetworkMode = "host",
            RestartPolicy = new RestartPolicy { Name = RestartPolicyKind.UnlessStopped },
            Binds = this.Binds().ToList(),
        };
        this.AddDevices(host);
        return new CreateContainerParameters
        {
            Name = this.ContainerName,
            Image = $"{this.Repository}:{tag}",
            Labels = new Dictionary<string, string> { [ServiceLabel] = service.ToString() },
            Env = this.Environment().Select(variable => $"{variable.Key}={variable.Value}").ToList(),
            HostConfig = host,
        };
    }

    /// <summary>
    /// The version a container of the image runs: its release tag, none for a service that updates itself
    /// </summary>
    /// <param name="tag">The tag of the image of the container</param>
    /// <returns>The version, none when it is not known</returns>
    public virtual string? VersionOf(string tag) => this.FixedTag is null ? tag : null;

    /// <summary>
    /// Creates the folders and the files of the data of the service that the container expects
    /// </summary>
    public virtual void Prepare()
    {
        Directory.CreateDirectory(this.DataFolder);
    }

    #endregion

    #region Protected methods

    /// <summary>
    /// The variables of the environment of the container
    /// </summary>
    /// <returns>The variables, by name</returns>
    protected abstract IReadOnlyDictionary<string, string> Environment();

    /// <summary>
    /// The host folders mounted in the container, as <c>host:container[:options]</c>
    /// </summary>
    /// <returns>The mounts</returns>
    protected abstract IEnumerable<string> Binds();

    /// <summary>
    /// Gives the container the devices of the host it uses; a service that uses none gives it none
    /// </summary>
    /// <param name="host">The settings of the container on the host</param>
    protected virtual void AddDevices(HostConfig host)
    {
    }

    #endregion

    #region Properties

    /// <summary>
    /// The image repository, as <c>caddy</c> or <c>ghcr.io/luxhpa/luxdsp</c>
    /// </summary>
    public abstract string Repository { get; }

    /// <summary>
    /// The tag the service always runs, for a service that updates itself; <see langword="null"/> when the panel
    /// installs release tags
    /// </summary>
    public virtual string? FixedTag => null;

    /// <summary>
    /// The name of the container
    /// </summary>
    public abstract string ContainerName { get; }

    /// <summary>
    /// The folder of the data of the service on the host
    /// </summary>
    public string DataFolder { get; }

    /// <summary>
    /// The settings of the panel
    /// </summary>
    protected PanelOptions Options { get; }

    #endregion
}
