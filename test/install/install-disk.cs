// Installs Lux OS on a disk with the installer of the stick, as its page does once the disk is confirmed.
// Usage: install-disk <disk> <slot image> <grub.cfg> <stick folder> <work folder>

#:sdk Microsoft.NET.Sdk.Web
#:property PublishAot=false
#:property TreatWarningsAsErrors=true
#:project ../../installer/LuxOs.Installer/LuxOs.Installer.csproj

using System.Globalization;
using LuxOs.Installer.Boot;
using LuxOs.Installer.Commands;
using LuxOs.Installer.Configuration;
using LuxOs.Installer.Disks;
using LuxOs.Installer.Installation;
using LuxOs.Installer.Partitioning;
using LuxOs.Installer.SystemImage;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

[assembly: System.Runtime.Versioning.SupportedOSPlatform("linux")]

string disk = args[0];
long bytes = long.Parse(File.ReadAllText($"/sys/class/block/{Path.GetFileName(disk)}/size"), CultureInfo.InvariantCulture) * 512;
InstallerOptions options = new InstallerOptions
{
    SlotImage = args[1],
    GrubConfig = args[2],
    StickMount = args[3],
    WorkDirectory = args[4],
    MinimumDiskBytes = PartitionLayout.SmallestDiskBytes,
};

CommandRunner commands = new CommandRunner(NullLogger<CommandRunner>.Instance);
LinuxInstaller installer = new LinuxInstaller(
    new PartitionLayout(options.MinimumDiskBytes),
    new RawSlotImage(options.SlotImage, options.GrubConfig, commands),
    new GrubBootloader(commands),
    commands,
    Options.Create(options));
await installer.InstallAsync(new Disk(disk, null, "Loop disk", null, bytes, 512, DiskTransport.Other), new ConsoleProgress(), CancellationToken.None);
Console.WriteLine("Installed");

/// <summary>
/// Writes each step and its share as it advances
/// </summary>
internal sealed class ConsoleProgress : IInstallProgress
{
    private (InstallStep Step, int Tenth) _last = (InstallStep.Prepare, -1);

    public void Report(InstallStep step, double share)
    {
        (InstallStep, int) now = (step, (int)(share * 10));
        if (now != this._last)
            Console.WriteLine($"{step} {share:P0}");
        this._last = now;
    }
}
