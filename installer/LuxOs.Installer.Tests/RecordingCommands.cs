using LuxOs.Installer.Commands;

namespace LuxOs.Installer.Tests;

/// <summary>
/// Keeps the commands it is asked to run, and fails the ones it is told to
/// </summary>
public sealed class RecordingCommands : ICommandRunner
{
    public List<(string Program, IReadOnlyList<string> Arguments)> Calls { get; } = [];

    /// <summary>
    /// The number of the command that fails, from zero
    /// </summary>
    public int? Failing { get; init; }

    public Task<string> RunAsync(string program, IReadOnlyList<string> arguments, CancellationToken cancellationToken, string? input = null)
    {
        this.Calls.Add((program, arguments));
        return this.Calls.Count - 1 == this.Failing ? throw new CommandException(program, 1, "failed") : Task.FromResult(string.Empty);
    }
}
