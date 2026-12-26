using System.Diagnostics;
using LuxOs.Commands;

namespace LuxOs.Installer.Commands;

/// <summary>
/// Runs the programs of the system as child processes
/// </summary>
public sealed class CommandRunner : ICommandRunner
{
    #region Fields

    /// <summary>
    /// The log of the commands
    /// </summary>
    private readonly ILogger<CommandRunner> _logger;

    #endregion

    #region Constructor

    /// <summary>
    /// Creates the runner
    /// </summary>
    /// <param name="logger">The log of the commands</param>
    public CommandRunner(ILogger<CommandRunner> logger)
    {
        this._logger = logger;
    }

    #endregion

    #region Public methods

    /// <inheritdoc />
    public async Task<string> RunAsync(string program, IReadOnlyList<string> arguments, CancellationToken cancellationToken, string? input = null)
    {
        string command = string.Join(' ', [program, .. arguments]);
        this._logger.LogInformation("Running {Command}", command);

        using Process process = Programs.Start(program, arguments);
        ProgramOutcome outcome = await Programs.CompleteAsync(process, input, cancellationToken);
        if (outcome.ExitCode != 0)
            throw new CommandException(command, outcome.ExitCode, outcome.Error);
        return outcome.Output;
    }

    #endregion
}
