using LuxOs.Installer.Commands;
using Microsoft.Extensions.Logging.Abstractions;

namespace LuxOs.Installer.Tests;

public sealed class CommandRunnerTests
{
    private static readonly CommandRunner s_commands = new CommandRunner(NullLogger<CommandRunner>.Instance);

    [Fact]
    public async Task ReadsTheOutputWhileItWritesTheInput()
    {
        // More than the pipes hold: cat stops reading until its output is read
        string text = new string('é', 1_000_000);

        Assert.Equal(text, await s_commands.RunAsync("cat", [], CancellationToken.None, text).WaitAsync(TimeSpan.FromSeconds(30)));
    }

    [Fact]
    public async Task FailsWithTheCommandItsCodeAndItsError()
    {
        CommandException error = await Assert.ThrowsAsync<CommandException>(
            () => s_commands.RunAsync("sh", ["-c", "echo output; echo wrong >&2; exit 3"], CancellationToken.None));

        Assert.Equal("sh -c echo output; echo wrong >&2; exit 3: exit code 3: wrong", error.Message);
        Assert.Equal(3, error.ExitCode);
    }
}
