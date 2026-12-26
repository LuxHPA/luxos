using System.Diagnostics;
using System.Text;

namespace LuxOs.Commands;

/// <summary>
/// The programs of the system, run as child processes with their standard streams redirected
/// </summary>
public static class Programs
{
    #region Public methods

    /// <summary>
    /// Starts a program
    /// </summary>
    /// <param name="program">The program, found on the path</param>
    /// <param name="arguments">Its arguments</param>
    /// <returns>The process</returns>
    public static Process Start(string program, IReadOnlyList<string> arguments)
    {
        ProcessStartInfo start = new ProcessStartInfo(program, arguments)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        return Process.Start(start)!;
    }

    /// <summary>
    /// Gives a program its input and waits for its end
    /// </summary>
    /// <param name="process">The program, just started</param>
    /// <param name="input">What it reads on its standard input, or <see langword="null"/> for nothing</param>
    /// <param name="cancellationToken">Stops the wait; the program goes on</param>
    /// <returns>How it ended</returns>
    public static async Task<ProgramOutcome> CompleteAsync(Process process, string? input, CancellationToken cancellationToken)
    {
        // The output is read while the input is written: a program that answers as it reads fills its pipe otherwise
        Task<string> output = process.StandardOutput.ReadToEndAsync(cancellationToken);
        Task<string> error = process.StandardError.ReadToEndAsync(cancellationToken);
        if (input is not null)
            await process.StandardInput.WriteAsync(input.AsMemory(), cancellationToken);
        process.StandardInput.Close();
        await process.WaitForExitAsync(cancellationToken);
        return new ProgramOutcome(process.ExitCode, await output, process.ExitCode == 0 ? string.Empty : await error);
    }

    #endregion
}

/// <summary>
/// How a program ended
/// </summary>
/// <param name="ExitCode">Its exit code</param>
/// <param name="Output">What it wrote on its standard output</param>
/// <param name="Error">What it wrote on its standard error, when the exit code is not 0</param>
public sealed record ProgramOutcome(int ExitCode, string Output, string Error);
