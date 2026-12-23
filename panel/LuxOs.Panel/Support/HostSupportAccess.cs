using LuxOs.Panel.Configuration;
using LuxOs.Panel.HostSystem;
using Microsoft.Extensions.Options;

namespace LuxOs.Panel.Support;

/// <summary>
/// The SSH access of Lux OS through <c>luxos-ssh</c> on the host, the command the console menu uses as well. It keeps its
/// credentials in the <c>ssh</c> folder of the data root, where a password file tells an access with a password from one
/// with a key
/// </summary>
public sealed class HostSupportAccess : ISupportAccess
{
    #region Constants

    /// <summary>
    /// The command of the host
    /// </summary>
    private const string Command = "luxos-ssh";

    /// <summary>
    /// The beginning of the messages of the command, left out of the errors the panel shows
    /// </summary>
    private const string MessagePrefix = Command + ": ";

    #endregion

    #region Fields

    /// <summary>
    /// The programs of the host
    /// </summary>
    private readonly HostShell _shell;

    /// <summary>
    /// The password file of the access
    /// </summary>
    private readonly string _passwordFile;

    #endregion

    #region Constructor

    /// <summary>
    /// Creates the access
    /// </summary>
    /// <param name="shell">The programs of the host</param>
    /// <param name="options">The settings of the panel, with the data root</param>
    public HostSupportAccess(HostShell shell, IOptions<PanelOptions> options)
    {
        this._shell = shell;
        this._passwordFile = Path.Combine(options.Value.DataRoot, "ssh", "password");
    }

    #endregion

    #region Public methods

    /// <inheritdoc />
    public async Task<SupportAccessState> StateAsync(CancellationToken cancellation)
    {
        string status;
        try
        {
            status = await this._shell.RunAsync(Command, ["status"], null, cancellation);
        }
        catch (HostCommandException)
        {
            return SupportAccessState.Unavailable;
        }
        if (Field(status, "state") != "enabled")
            return SupportAccessState.Off;
        return File.Exists(this._passwordFile) ? SupportAccessState.OnWithPassword : SupportAccessState.OnWithKey;
    }

    /// <inheritdoc />
    public Task EnableWithKeyAsync(string publicKey, CancellationToken cancellation) =>
        this.RunAsync(["enable", "--authorized-key", publicKey], null, cancellation);

    /// <inheritdoc />
    public Task EnableWithPasswordAsync(string password, CancellationToken cancellation) =>
        this.RunAsync(["enable", "--password-stdin"], password + "\n", cancellation);

    /// <inheritdoc />
    public Task DisableAsync(CancellationToken cancellation) => this.RunAsync(["disable"], null, cancellation);

    #endregion

    #region Private methods

    /// <summary>
    /// A field of the status, one <c>key=value</c> per line
    /// </summary>
    /// <param name="status">The status</param>
    /// <param name="key">The key</param>
    /// <returns>Its value, or <see langword="null"/> when the status has no such field</returns>
    private static string? Field(string status, string key) =>
        status.Split('\n')
            .Select(line => line.Split('=', 2))
            .Where(pair => pair.Length == 2 && pair[0] == key)
            .Select(pair => pair[1].Trim())
            .FirstOrDefault();

    /// <summary>
    /// Runs the command, with the reason it gives when it refuses
    /// </summary>
    /// <param name="arguments">Its arguments</param>
    /// <param name="input">Its standard input, if any</param>
    /// <param name="cancellation">Cancels the command</param>
    /// <returns>A task that completes when the command ended</returns>
    /// <exception cref="InvalidOperationException">The command failed or refused the credentials</exception>
    private async Task RunAsync(IReadOnlyList<string> arguments, string? input, CancellationToken cancellation)
    {
        try
        {
            await this._shell.RunAsync(Command, arguments, input, cancellation);
        }
        catch (HostCommandException error)
        {
            string reason = error.Error.StartsWith(MessagePrefix, StringComparison.Ordinal) ? error.Error[MessagePrefix.Length..] : error.Error;
            throw new InvalidOperationException(reason.Length > 0 ? reason : error.Message, error);
        }
    }

    #endregion
}
