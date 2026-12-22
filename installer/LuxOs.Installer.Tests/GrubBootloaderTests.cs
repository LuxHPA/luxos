using LuxOs.Installer.Boot;
using LuxOs.Installer.Commands;

namespace LuxOs.Installer.Tests;

public sealed class GrubBootloaderTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("grub-").FullName;

    [Fact]
    public async Task InstallsBothFirmwaresThenStartsTheEnvironmentWithSlotABootable()
    {
        string efi = Directory.CreateDirectory(Path.Combine(this._folder, "efi")).FullName;
        string boot = Directory.CreateDirectory(Path.Combine(this._folder, "boot")).FullName;
        Directory.CreateDirectory(Path.Combine(boot, "grub"));
        string config = Path.Combine(this._folder, "grub.cfg");
        await File.WriteAllTextAsync(config, "boot\n");
        RecordingCommands commands = new RecordingCommands();

        await new GrubBootloader(commands).InstallAsync("/dev/sda", efi, boot, config, new Progress<double>(), CancellationToken.None);

        string environment = Path.Combine(boot, "grub", "grubenv");
        Assert.Equal(["grub-install", "grub-install", "grub-install", "grub-editenv", "grub-editenv"], commands.Calls.Select(call => call.Program));
        Assert.Equal([environment, "create"], commands.Calls[3].Arguments);
        Assert.Equal([environment, "set", "ORDER=A B", "A_OK=1", "A_TRY=0", "B_OK=0", "B_TRY=0"], commands.Calls[4].Arguments);
        Assert.Equal("boot\n", await File.ReadAllTextAsync(Path.Combine(boot, "grub", "grub.cfg")));
    }

    public void Dispose() => Directory.Delete(this._folder, recursive: true);

    private sealed class RecordingCommands : ICommandRunner
    {
        public List<(string Program, IReadOnlyList<string> Arguments)> Calls { get; } = [];

        public Task<string> RunAsync(string program, IReadOnlyList<string> arguments, CancellationToken cancellationToken, string? input = null)
        {
            this.Calls.Add((program, arguments));
            return Task.FromResult(string.Empty);
        }
    }
}
