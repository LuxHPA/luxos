using LuxOs.Installer.Boot;

namespace LuxOs.Installer.Tests;

public sealed class GrubBootloaderTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("grub-").FullName;

    [Fact]
    public async Task InstallsBothFirmwaresThenStartsTheEnvironmentWithSlotABootable()
    {
        RecordingCommands commands = new RecordingCommands();

        string boot = await this.InstallAsync(commands);

        string environment = Path.Combine(boot, "grub", "grubenv");
        Assert.Equal(["grub-install", "grub-install", "grub-install", "grub-editenv", "grub-editenv"], commands.Calls.Select(call => call.Program));
        Assert.Equal([environment, "create"], commands.Calls[3].Arguments);
        Assert.Equal([environment, "set", "ORDER=A B", "A_OK=1", "A_TRY=0", "B_OK=0", "B_TRY=0"], commands.Calls[4].Arguments);
        Assert.Equal("boot\n", await File.ReadAllTextAsync(Path.Combine(boot, "grub", "grub.cfg")));
    }

    [Fact]
    public async Task FirmwareThatTakesNoEntryStartsFromTheRemovablePath()
    {
        RecordingCommands commands = new RecordingCommands { Failing = 2 };

        await this.InstallAsync(commands);

        Assert.Equal(["grub-install", "grub-install", "grub-install", "grub-install", "grub-editenv", "grub-editenv"], commands.Calls.Select(call => call.Program));
        Assert.Contains("--no-nvram", commands.Calls[3].Arguments);
    }

    public void Dispose() => Directory.Delete(this._folder, recursive: true);

    private async Task<string> InstallAsync(RecordingCommands commands)
    {
        string efi = Directory.CreateDirectory(Path.Combine(this._folder, "efi")).FullName;
        string boot = Directory.CreateDirectory(Path.Combine(this._folder, "boot")).FullName;
        Directory.CreateDirectory(Path.Combine(boot, "grub"));
        string config = Path.Combine(this._folder, "grub.cfg");
        await File.WriteAllTextAsync(config, "boot\n");

        await new GrubBootloader(commands).InstallAsync("/dev/sda", efi, boot, config, new Progress<double>(), CancellationToken.None);
        return boot;
    }
}
