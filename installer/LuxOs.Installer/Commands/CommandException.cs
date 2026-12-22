namespace LuxOs.Installer.Commands;

/// <summary>
/// A program ended with an exit code other than 0; the message is the command, the code and what the program wrote
/// on its standard error
/// </summary>
public sealed class CommandException : Exception
{
    #region Constructor

    /// <summary>
    /// Creates the exception
    /// </summary>
    /// <param name="command">The command line</param>
    /// <param name="exitCode">The exit code</param>
    /// <param name="error">What the program wrote on its standard error</param>
    public CommandException(string command, int exitCode, string error)
        : base($"{command}: exit code {exitCode}{(string.IsNullOrWhiteSpace(error) ? string.Empty : $": {error.Trim()}")}")
    {
        this.ExitCode = exitCode;
    }

    #endregion

    #region Properties

    /// <summary>
    /// The exit code
    /// </summary>
    public int ExitCode { get; }

    #endregion
}
