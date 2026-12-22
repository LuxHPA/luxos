using System.Text.Json;
using LuxOs.Panel.Configuration;
using Microsoft.Extensions.Options;

namespace LuxOs.Panel.Alerts;

/// <summary>
/// The alerts, shown only in the panel: the outcomes the panel records, kept in its data across restarts until
/// dismissed, and the faults of the sources of the system
/// </summary>
public sealed class AlertBoard
{
    #region Static fields

    /// <summary>
    /// The format of the file of the outcomes
    /// </summary>
    private static readonly JsonSerializerOptions s_json = new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true };

    #endregion

    #region Fields

    /// <summary>
    /// The sources of faults
    /// </summary>
    private readonly IReadOnlyList<IAlertSource> _sources;

    /// <summary>
    /// The file of the outcomes
    /// </summary>
    private readonly string _file;

    /// <summary>
    /// Guards the outcomes
    /// </summary>
    private readonly Lock _lock = new Lock();

    /// <summary>
    /// The outcomes, the most recent last
    /// </summary>
    private List<Alert> _outcomes;

    #endregion

    #region Constructor

    /// <summary>
    /// Creates the board with the outcomes kept in the data of the panel
    /// </summary>
    /// <param name="sources">The sources of faults</param>
    /// <param name="options">The settings of the panel</param>
    public AlertBoard(IEnumerable<IAlertSource> sources, IOptions<PanelOptions> options)
    {
        this._sources = sources.ToList();
        this._file = Path.Combine(options.Value.DataRoot, "panel", "alerts.json");
        this._outcomes = File.Exists(this._file)
            ? JsonSerializer.Deserialize<List<Alert>>(File.ReadAllText(this._file), s_json)!
            : [];
    }

    #endregion

    #region Public methods

    /// <summary>
    /// The alerts in force, the most recent first
    /// </summary>
    /// <param name="cancellation">Cancels the reading of the sources</param>
    /// <returns>The alerts</returns>
    public async Task<IReadOnlyList<Alert>> ReadAsync(CancellationToken cancellation)
    {
        List<Alert> alerts;
        lock (this._lock)
            alerts = [.. this._outcomes];
        foreach (IAlertSource source in this._sources)
            alerts.AddRange(await source.ReadAsync(cancellation));
        return alerts.OrderByDescending(alert => alert.Time).ToList();
    }

    /// <summary>
    /// Records an outcome
    /// </summary>
    /// <param name="severity">Whether it succeeded or failed</param>
    /// <param name="code">What happened</param>
    /// <param name="values">The values of its text</param>
    public void Record(AlertSeverity severity, AlertCode code, params string[] values)
    {
        lock (this._lock)
        {
            this._outcomes.Add(new Alert(Guid.NewGuid(), DateTimeOffset.UtcNow, severity, code, values, true));
            this.Save();
        }
        this.Changed?.Invoke();
    }

    /// <summary>
    /// Dismisses an outcome
    /// </summary>
    /// <param name="id">The outcome</param>
    public void Dismiss(Guid id)
    {
        lock (this._lock)
        {
            this._outcomes = this._outcomes.Where(alert => alert.Id != id).ToList();
            this.Save();
        }
        this.Changed?.Invoke();
    }

    #endregion

    #region Private methods

    /// <summary>
    /// Writes the outcomes to their file
    /// </summary>
    private void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(this._file)!);
        File.WriteAllText(this._file, JsonSerializer.Serialize(this._outcomes, s_json));
    }

    #endregion

    #region Events

    /// <summary>
    /// Raised when an outcome is recorded or dismissed
    /// </summary>
    public event Action? Changed;

    #endregion
}
