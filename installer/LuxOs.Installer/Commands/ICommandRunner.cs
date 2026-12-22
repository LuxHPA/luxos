namespace LuxOs.Installer.Commands;

/// <summary>
/// Runs the programs of the system
/// </summary>
public interface ICommandRunner
{
    /// <summary>
    /// Runs a program to its end
    /// </summary>
    /// <param name="program">The program, found on the path</param>
    /// <param name="arguments">Its arguments</param>
    /// <param name="cancellationToken">Stops the program</param>
    /// <param name="input">What the program reads on its standard input</param>
    /// <returns>What the program wrote on its standard output</returns>
    /// <exception cref="CommandException">The program ended with an exit code other than 0</exception>
    Task<string> RunAsync(string program, IReadOnlyList<string> arguments, CancellationToken cancellationToken, string? input = null);
}
