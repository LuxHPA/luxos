using LuxHPA.Web.Hosting;
using LuxOs.Panel.Configuration;
using Microsoft.Extensions.Options;

namespace LuxOs.Panel.Setup;

/// <summary>
/// The configuration of the appliance in <c>appliance.json</c> of the data root, read at the start of the panel and
/// written whole at every change
/// </summary>
public sealed class ApplianceStore
{
    #region Constants

    /// <summary>
    /// The name of the file in the data root
    /// </summary>
    public const string FileName = "appliance.json";

    #endregion

    #region Fields

    /// <summary>
    /// The file
    /// </summary>
    private readonly string _file;

    /// <summary>
    /// Lets one writing run at a time
    /// </summary>
    private readonly SemaphoreSlim _writing = new SemaphoreSlim(1, 1);

    #endregion

    #region Constructor

    /// <summary>
    /// Creates the store and reads the file
    /// </summary>
    /// <param name="options">The settings of the panel, with the data root</param>
    public ApplianceStore(IOptions<PanelOptions> options)
    {
        this._file = Path.Combine(options.Value.DataRoot, FileName);
        this.Current = this.Read();
    }

    #endregion

    #region Public methods

    /// <summary>
    /// Changes the configuration and writes it
    /// </summary>
    /// <param name="change">The change, from the current configuration</param>
    /// <returns>A task that completes when the file holds the change</returns>
    public async Task UpdateAsync(Func<ApplianceSettings, ApplianceSettings> change)
    {
        await this._writing.WaitAsync();
        try
        {
            ApplianceSettings next = change(this.Current);
            DataFile.Write(this._file, next);
            this.Current = next;
        }
        finally
        {
            this._writing.Release();
        }
        this.Changed?.Invoke();
    }

    /// <summary>
    /// Reads the file again, as after a restore put another in place, with a change
    /// </summary>
    /// <param name="change">The change, from the configuration read</param>
    /// <returns>A task that completes when the file holds the change</returns>
    public Task ReloadAsync(Func<ApplianceSettings, ApplianceSettings> change)
    {
        ApplianceSettings read = this.Read();
        return this.UpdateAsync(_ => change(read));
    }

    #endregion

    #region Private methods

    /// <summary>
    /// Reads the file
    /// </summary>
    /// <returns>The configuration, the initial one without a file</returns>
    private ApplianceSettings Read() => DataFile.Read(this._file, ApplianceSettings.Initial);

    #endregion

    #region Properties

    /// <summary>
    /// The configuration
    /// </summary>
    public ApplianceSettings Current { get; private set; }

    #endregion

    #region Events

    /// <summary>
    /// Raised after a change
    /// </summary>
    public event Action? Changed;

    #endregion
}
