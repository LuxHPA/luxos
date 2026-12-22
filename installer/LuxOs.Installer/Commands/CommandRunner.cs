using System.Diagnostics;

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
        ProcessStartInfo start = new ProcessStartInfo(program, arguments)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        string command = string.Join(' ', [program, .. arguments]);
        this._logger.LogInformation("Running {Command}", command);

        using Process process = Process.Start(start)!;
        Task<string> output = process.StandardOutput.ReadToEndAsync(cancellationToken);
        Task<string> error = process.StandardError.ReadToEndAsync(cancellationToken);
        if (input is not null)
            await process.StandardInput.WriteAsync(input.AsMemory(), cancellationToken);
        process.StandardInput.Close();
        await process.WaitForExitAsync(cancellationToken);

        if (process.ExitCode != 0)
            throw new CommandException(command, process.ExitCode, await error);
        return await output;
    }

    #endregion
}
