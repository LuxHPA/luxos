using System.Text.Json;
using LuxOs.Panel.Alerts;
using LuxOs.Panel.Configuration;
using LuxOs.Panel.HostSystem;
using LuxOs.Panel.Player;
using LuxOs.Panel.Releases;
using Microsoft.Extensions.Options;

namespace LuxOs.Panel.SystemImage;

/// <summary>
/// The update of Lux OS, one at a time for the whole panel: the bundle of the release is downloaded to the data
/// partition, resuming an earlier download of the same bundle, checked against the checksums of the release, installed
/// by RAUC in the other slot and deleted, or a bundle uploaded from a computer is installed; the new system runs after a
/// restart. RAUC writes only the other slot, so a failure leaves the running system as it was. The update goes on when
/// the page that asked for it closes; its outcome is recorded among the alerts
/// </summary>
public sealed class SystemUpdate
{
    #region Constants

    /// <summary>
    /// The name of Lux OS in the alerts
    /// </summary>
    public const string Name = "Lux OS";

    #endregion

    #region Fields

    /// <summary>
    /// The system image of the host
    /// </summary>
    private readonly ISystemImage _image;

    /// <summary>
    /// The client of the downloads
    /// </summary>
    private readonly HttpClient _http;

    /// <summary>
    /// The alerts
    /// </summary>
    private readonly AlertBoard _alerts;

    /// <summary>
    /// The folder of the download, on the data partition
    /// </summary>
    private readonly string _folder;

    /// <summary>
    /// Stops the update when the panel stops
    /// </summary>
    private readonly CancellationToken _stopping;

    /// <summary>
    /// The log of the panel
    /// </summary>
    private readonly ILogger<SystemUpdate> _logger;

    /// <summary>
    /// Lets one update run at a time
    /// </summary>
    private readonly SemaphoreSlim _running = new SemaphoreSlim(1, 1);

    #endregion

    #region Constructor

    /// <summary>
    /// Creates the update
    /// </summary>
    /// <param name="image">The system image of the host</param>
    /// <param name="http">The client of the downloads</param>
    /// <param name="alerts">The alerts</param>
    /// <param name="options">The settings of the panel, with the data folder</param>
    /// <param name="lifetime">The life of the panel</param>
    /// <param name="logger">The log of the panel</param>
    public SystemUpdate(ISystemImage image, HttpClient http, AlertBoard alerts, IOptions<PanelOptions> options, IHostApplicationLifetime lifetime, ILogger<SystemUpdate> logger)
    {
        this._image = image;
        this._http = http;
        this._alerts = alerts;
        this._folder = Path.Combine(options.Value.DataRoot, "luxos.download");
        this._stopping = lifetime.ApplicationStopping;
        this._logger = logger;
    }

    #endregion

    #region Public methods

    /// <summary>
    /// Reads the version and the slots of the system again
    /// </summary>
    /// <param name="cancellation">Cancels the reading</param>
    /// <returns>A task that completes when <see cref="State"/> holds the new reading</returns>
    public async Task RefreshAsync(CancellationToken cancellation)
    {
        try
        {
            this.State = new SystemState(await this._image.InstalledVersionAsync(cancellation), await this._image.SlotsAsync(cancellation));
        }
        catch (Exception error) when (error is HostCommandException or IOException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            this._logger.LogWarning("the state of Lux OS could not be read: {Error}", error.Message);
            this.State = null;
        }
        this.Changed?.Invoke();
    }

    /// <summary>
    /// Installs a release in the other slot
    /// </summary>
    /// <param name="release">The release</param>
    /// <returns>A task that completes when the other slot holds the release, which runs after a restart</returns>
    public Task UpdateAsync(SystemRelease release) => this.RunAsync(release.Version.ToString(), async cancellation =>
    {
        string bundle = Path.Combine(this._folder, release.BundleName);
        Directory.CreateDirectory(this._folder);
        // A partial download of another bundle has no use any more
        foreach (string file in Directory.EnumerateFiles(this._folder).Where(file => file != bundle))
            File.Delete(file);

        this.Report(SystemUpdateStep.Downloading, 0);
        ChecksumList checksums = ChecksumList.Parse(await this._http.GetStringAsync(release.Checksums, cancellation));
        await new FileDownload(this._http).DownloadAsync(release.Bundle, bundle, percent => this.Report(SystemUpdateStep.Downloading, percent), cancellation);

        this.Report(SystemUpdateStep.Verifying, null);
        try
        {
            await using FileStream file = File.OpenRead(bundle);
            await checksums.VerifyAsync(release.BundleName, file, cancellation);
            await this.InstallBundleAsync(bundle, cancellation);
        }
        finally
        {
            File.Delete(bundle);
        }
    });

    /// <summary>
    /// Installs in the other slot a bundle already on the data partition, whose signature RAUC checks again
    /// </summary>
    /// <param name="bundle">The bundle</param>
    /// <param name="version">The version it declares</param>
    /// <returns>A task that completes when the other slot holds the bundle, which runs after a restart</returns>
    public Task InstallAsync(string bundle, string version) => this.RunAsync(version, cancellation => this.InstallBundleAsync(bundle, cancellation));

    /// <summary>
    /// Restarts the host, which boots the slot of the last installation
    /// </summary>
    /// <returns>A task that completes when the restart started</returns>
    public Task RebootAsync() => this._image.RebootAsync(this._stopping);

    /// <summary>
    /// Shuts the host down
    /// </summary>
    /// <returns>A task that completes when the shutdown started</returns>
    public Task ShutDownAsync() => this._image.ShutDownAsync(this._stopping);

    #endregion

    #region Private methods

    /// <summary>
    /// Runs an update, the only one, and records its outcome among the alerts
    /// </summary>
    /// <param name="version">The version it installs</param>
    /// <param name="work">The update, stopped when the panel stops</param>
    /// <returns>A task that completes when the update ended</returns>
    private async Task RunAsync(string version, Func<CancellationToken, Task> work)
    {
        if (!await this._running.WaitAsync(0))
            throw new InvalidOperationException("the system is being updated");

        try
        {
            await work(this._stopping);
            this._alerts.Record(AlertSeverity.Success, AlertCode.UpdateSucceeded, Name, version);
        }
        catch (Exception error)
        {
            this._alerts.Record(AlertSeverity.Failure, AlertCode.UpdateFailed, Name, version, error.Message);
            throw;
        }
        finally
        {
            this.Step = null;
            this.Percent = null;
            this._running.Release();
            await this.RefreshAsync(CancellationToken.None);
        }
    }

    /// <summary>
    /// Has RAUC write a bundle in the other slot
    /// </summary>
    /// <param name="bundle">The bundle</param>
    /// <param name="cancellation">Cancels the wait for the installation</param>
    /// <returns>A task that completes when the slot holds the new system</returns>
    private async Task InstallBundleAsync(string bundle, CancellationToken cancellation)
    {
        this.Report(SystemUpdateStep.Installing, 0);
        await this._image.InstallAsync(bundle, percent => this.Report(SystemUpdateStep.Installing, percent), cancellation);
    }

    /// <summary>
    /// Records the step of the update and its progress
    /// </summary>
    /// <param name="step">The step</param>
    /// <param name="percent">Its percentage, or <see langword="null"/> for a step without one</param>
    private void Report(SystemUpdateStep step, int? percent)
    {
        this.Step = step;
        this.Percent = percent;
        this.Changed?.Invoke();
    }

    #endregion

    #region Properties

    /// <summary>
    /// The version and the slots of the system at the last reading, or <see langword="null"/> when they could not be read
    /// </summary>
    public SystemState? State { get; private set; }

    /// <summary>
    /// The step of the update running, or <see langword="null"/> when none runs
    /// </summary>
    public SystemUpdateStep? Step { get; private set; }

    /// <summary>
    /// The percentage of the step, when it has one
    /// </summary>
    public int? Percent { get; private set; }

    #endregion

    #region Events

    /// <summary>
    /// Raised when the state of the system is read and as the update moves on
    /// </summary>
    public event Action? Changed;

    #endregion
}

/// <summary>
/// The version and the slots of the system
/// </summary>
/// <param name="Version">The version the system runs, or <see langword="null"/> when it declares none</param>
/// <param name="Slots">The slots</param>
public sealed record SystemState(SemanticVersion? Version, SlotOverview Slots);

/// <summary>
/// A step of the update of the system
/// </summary>
public enum SystemUpdateStep
{
    /// <summary>
    /// The bundle downloads
    /// </summary>
    Downloading,

    /// <summary>
    /// The bundle is checked against its checksum
    /// </summary>
    Verifying,

    /// <summary>
    /// RAUC writes the other slot
    /// </summary>
    Installing,
}
