using System.Runtime.Versioning;
using LuxOs.Installer.Boot;
using LuxOs.Installer.Commands;
using LuxOs.Installer.Configuration;
using LuxOs.Installer.Disks;
using LuxOs.Installer.Installation;
using LuxOs.Installer.Partitioning;
using LuxOs.Installer.SystemImage;
using Microsoft.Extensions.Options;

namespace LuxOs.Installer.Tests;

[SupportedOSPlatform("linux")]
public sealed class LinuxInstallerTests
{
    /// <summary>
    /// The name of the chosen disk now belongs to another disk, or to none
    /// </summary>
    [Theory]
    [InlineData("""{"name":"sdb","path":"/dev/sdb","type":"disk","size":64000000000,"ro":false,"tran":"usb","subsystems":"block:scsi:usb:pci","vendor":"Samsung","model":"T7","serial":"MUSIC","log-sec":512}""")]
    [InlineData("")]
    public async Task ErasesOnlyTheDiskChosen(string attached)
    {
        IOptions<InstallerOptions> options = Options.Create(new InstallerOptions());
        RecordingCommands commands = new RecordingCommands();
        LinuxInstaller installer = new LinuxInstaller(
            new DiskInventory(new Devices(attached), options),
            new PartitionLayout(options.Value.MinimumDiskBytes),
            new AnySystem(),
            new GrubBootloader(commands),
            commands,
            options);
        Disk chosen = new Disk("/dev/sdb", "Samsung", "T7", "STICK", 64_000_000_000, 512, DiskTransport.Usb);

        await Assert.ThrowsAsync<InvalidOperationException>(() => installer.InstallAsync(chosen, new Silence(), CancellationToken.None));

        Assert.Empty(commands.Calls);
    }

    private sealed class Devices(string attached) : IBlockDeviceSource
    {
        public Task<string> ReadAsync(CancellationToken cancellationToken) => Task.FromResult($$"""{"blockdevices":[{{attached}}]}""");
    }

    private sealed class AnySystem : ISystemImage
    {
        public string GrubConfig => string.Empty;

        public void Check(long slotBytes)
        {
        }

        public Task WriteAsync(string slot, IProgress<double> progress, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task VerifyAsync(string slot, IProgress<double> progress, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class Silence : IInstallProgress
    {
        public void Report(InstallStep step, double share)
        {
        }
    }
}
