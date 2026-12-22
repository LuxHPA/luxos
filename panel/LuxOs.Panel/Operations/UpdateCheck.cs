using LuxOs.Panel.Catalog;
using LuxOs.Panel.Configuration;
using LuxOs.Panel.Releases;
using Microsoft.Extensions.Options;

namespace LuxOs.Panel.Operations;

/// <summary>
/// The versions available, checked on request: Lux OS from its releases, Lux from the releases of LuxDSP and LuxPlayer,
/// the other services from the release tags of their images. Roon Server updates itself and is not checked
/// </summary>
public sealed class UpdateCheck
{
    #region Fields

    /// <summary>
    /// The releases of Lux OS
    /// </summary>
    private readonly ISystemReleases _system;

    /// <summary>
    /// The releases of Lux
    /// </summary>
    private readonly LuxReleases _lux;

    /// <summary>
    /// The registries of the images
    /// </summary>
    private readonly ImageRegistry _registry;

    /// <summary>
    /// The image repository of each service checked by its tags
    /// </summary>
    private readonly IReadOnlyDictionary<ServiceId, string> _repositories;

    /// <summary>
    /// Lets one check run at a time
    /// </summary>
    private readonly SemaphoreSlim _checking = new SemaphoreSlim(1, 1);

    /// <summary>
    /// The log of the panel
    /// </summary>
    private readonly ILogger<UpdateCheck> _logger;

    #endregion

    #region Constructor

    /// <summary>
    /// Creates the check
    /// </summary>
    /// <param name="system">The releases of Lux OS</param>
    /// <param name="lux">The releases of Lux</param>
    /// <param name="registry">The registries of the images</param>
    /// <param name="catalog">The catalog</param>
    /// <param name="options">The settings of the panel, with the image of the panel</param>
    /// <param name="logger">The log of the panel</param>
    public UpdateCheck(ISystemReleases system, LuxReleases lux, ImageRegistry registry, ServiceCatalog catalog, IOptions<PanelOptions> options, ILogger<UpdateCheck> logger)
    {
        this._logger = logger;
        this._system = system;
        this._lux = lux;
        this._registry = registry;
        Dictionary<ServiceId, string> repositories = catalog.Entries
            .Where(entry => entry.Update == UpdatePolicy.Image && entry.Container is not null)
            .ToDictionary(entry => entry.Id, entry => entry.Container!.Repository);
        repositories[ServiceId.Panel] = options.Value.PanelImage;
        this._repositories = repositories;
    }

    #endregion

    #region Public methods

    /// <summary>
    /// Checks every source again
    /// </summary>
    /// <param name="cancellation">Cancels the requests</param>
    /// <returns>A task that completes when <see cref="Result"/> holds the new check</returns>
    public async Task CheckAsync(CancellationToken cancellation)
    {
        await this._checking.WaitAsync(cancellation);
        try
        {
            this.Checking = true;
            this.Changed?.Invoke();
            Task<Available<SystemRelease?>> system = this.Read("Lux OS", () => this._system.LatestAsync(cancellation));
            Task<Available<LuxRelease?>> lux = this.Read("Lux", () => this._lux.LatestAsync(cancellation));
            Dictionary<ServiceId, Task<Available<SemanticVersion?>>> images = this._repositories.ToDictionary(
                pair => pair.Key,
                pair => this.Read(pair.Value, () => this._registry.HighestVersionAsync(pair.Value, cancellation)));
            await Task.WhenAll(images.Values.Cast<Task>().Append(lux).Append(system));
            this.Result = new UpdateResult(DateTimeOffset.UtcNow, await system, await lux, images.ToDictionary(pair => pair.Key, pair => pair.Value.Result));
        }
        finally
        {
            this.Checking = false;
            this._checking.Release();
            this.Changed?.Invoke();
        }
    }

    #endregion

    #region Private methods

    /// <summary>
    /// Reads a source, keeping its failure as the result and in the log
    /// </summary>
    /// <typeparam name="T">The type of the value read</typeparam>
    /// <param name="source">The name of the source in the log</param>
    /// <param name="read">Reads the source</param>
    /// <returns>The value, or the failure</returns>
    private async Task<Available<T>> Read<T>(string source, Func<Task<T>> read)
    {
        try
        {
            return new Available<T>(await read(), null);
        }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or InvalidOperationException)
        {
            this._logger.LogWarning("the versions of {Source} could not be read: {Error}", source, error.Message);
            return new Available<T>(default, error.Message);
        }
    }

    #endregion

    #region Properties

    /// <summary>
    /// The last check, or <see langword="null"/> before the first
    /// </summary>
    public UpdateResult? Result { get; private set; }

    /// <summary>
    /// Whether a check runs
    /// </summary>
    public bool Checking { get; private set; }

    #endregion

    #region Events

    /// <summary>
    /// Raised when a check starts and ends
    /// </summary>
    public event Action? Changed;

    #endregion
}

/// <summary>
/// The versions available at a check
/// </summary>
/// <param name="Time">When the check ended</param>
/// <param name="System">The latest release of Lux OS</param>
/// <param name="Lux">The latest version of Lux</param>
/// <param name="Images">The latest release tag of each service checked by its image</param>
public sealed record UpdateResult(DateTimeOffset Time, Available<SystemRelease?> System, Available<LuxRelease?> Lux, IReadOnlyDictionary<ServiceId, Available<SemanticVersion?>> Images);

/// <summary>
/// What a source answered
/// </summary>
/// <typeparam name="T">The type of the value</typeparam>
/// <param name="Value">The value, when the source answered</param>
/// <param name="Error">Why the source did not answer, or <see langword="null"/> when it did</param>
public sealed record Available<T>(T? Value, string? Error);
