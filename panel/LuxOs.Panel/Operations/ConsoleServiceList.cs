using System.Text.Json;
using LuxOs.Panel.Catalog;
using LuxOs.Panel.Configuration;
using Microsoft.Extensions.Options;

namespace LuxOs.Panel.Operations;

/// <summary>
/// The services the screen of the console shows with their addresses: the installed ones among LuxDSP, LMS and Roon, in
/// <c>console/services.json</c> of the data root. The list follows every reading of the services, starting with one when
/// the panel starts, and the file is written whole, through a temporary file and a rename, only when the list changes
/// </summary>
public sealed class ConsoleServiceList : IHostedService
{
    #region Static fields

    /// <summary>
    /// The services of the screen, by their names in the file
    /// </summary>
    private static readonly IReadOnlyDictionary<ServiceId, string> s_names = new Dictionary<ServiceId, string>
    {
        [ServiceId.LuxDsp] = "luxdsp",
        [ServiceId.Lms] = "lms",
        [ServiceId.Roon] = "roon",
    };

    #endregion

    #region Fields

    /// <summary>
    /// The state of the services
    /// </summary>
    private readonly ServiceBoard _board;

    /// <summary>
    /// The log of the panel
    /// </summary>
    private readonly ILogger<ConsoleServiceList> _logger;

    /// <summary>
    /// The file
    /// </summary>
    private readonly string _file;

    /// <summary>
    /// Lets one writing run at a time
    /// </summary>
    private readonly Lock _writing = new Lock();

    /// <summary>
    /// The content written last
    /// </summary>
    private string? _written;

    #endregion

    #region Constructor

    /// <summary>
    /// Creates the list
    /// </summary>
    /// <param name="board">The state of the services</param>
    /// <param name="options">The settings of the panel, with the data root</param>
    /// <param name="logger">The log of the panel</param>
    public ConsoleServiceList(ServiceBoard board, IOptions<PanelOptions> options, ILogger<ConsoleServiceList> logger)
    {
        this._board = board;
        this._logger = logger;
        this._file = Path.Combine(options.Value.DataRoot, "console", "services.json");
    }

    #endregion

    #region Public methods

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        this._board.Changed += this.Write;
        // The first reading waits for Docker, which the start of the panel does not
        _ = Task.Run(async () =>
        {
            try
            {
                await this._board.RefreshAsync(CancellationToken.None);
            }
            catch (Exception error)
            {
                this._logger.LogWarning(error, "the services could not be read");
            }
        }, CancellationToken.None);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken)
    {
        this._board.Changed -= this.Write;
        return Task.CompletedTask;
    }

    /// <summary>
    /// The content of the file for the services installed
    /// </summary>
    /// <param name="installed">The services installed</param>
    /// <returns>The content</returns>
    public static string Content(IEnumerable<ServiceId> installed) =>
        JsonSerializer.Serialize(new { services = installed.Where(s_names.ContainsKey).Select(id => s_names[id]).ToArray() });

    #endregion

    #region Private methods

    /// <summary>
    /// Writes the services installed, once every service has a known state
    /// </summary>
    private void Write()
    {
        IReadOnlyList<ServiceStatus> statuses = this._board.Statuses;
        if (statuses.Any(status => status.State == ServiceState.Unknown))
            return;

        string content = Content(statuses.Where(status => status.Installed).Select(status => status.Entry.Id));
        lock (this._writing)
        {
            if (content == this._written)
                return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(this._file)!);
                string temporary = this._file + ".tmp";
                File.WriteAllText(temporary, content + "\n");
                File.Move(temporary, this._file, true);
                this._written = content;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                this._logger.LogWarning(error, "the services of the console could not be written");
            }
        }
    }

    #endregion
}
