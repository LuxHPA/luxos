using System.Globalization;
using System.Runtime.Versioning;
using LuxOs.Installer.Boot;
using LuxOs.Installer.Commands;
using LuxOs.Installer.Configuration;
using LuxOs.Installer.Disks;
using LuxOs.Installer.Network;
using LuxOs.Installer.Partitioning;
using LuxOs.Installer.SystemImage;
using Microsoft.Extensions.Options;

namespace LuxOs.Installer.Installation;

/// <summary>
/// The installation on Linux: the GPT with sfdisk, the file systems with mkfs, the system streamed into slot A and
/// read back, GRUB for both firmwares, and the network file turned into NetworkManager connections on the data
/// partition, where the installed system keeps them
/// </summary>
[SupportedOSPlatform("linux")]
public sealed class LinuxInstaller : IInstaller
{
    #region Constants

    /// <summary>
    /// The folder of the NetworkManager connections on the data partition
    /// </summary>
    private const string ConnectionsFolder = "etc/NetworkManager/system-connections";

    #endregion

    #region Fields

    /// <summary>
    /// The disks of the machine
    /// </summary>
    private readonly DiskInventory _inventory;

    /// <summary>
    /// The layout of the system disk
    /// </summary>
    private readonly PartitionLayout _layout;

    /// <summary>
    /// The system the stick installs
    /// </summary>
    private readonly ISystemImage _image;

    /// <summary>
    /// GRUB
    /// </summary>
    private readonly GrubBootloader _bootloader;

    /// <summary>
    /// The runner of the commands
    /// </summary>
    private readonly ICommandRunner _commands;

    /// <summary>
    /// The settings of the installer
    /// </summary>
    private readonly InstallerOptions _options;

    #endregion

    #region Constructor

    /// <summary>
    /// Creates the installer
    /// </summary>
    /// <param name="inventory">The disks of the machine</param>
    /// <param name="layout">The layout of the system disk</param>
    /// <param name="image">The system the stick installs</param>
    /// <param name="bootloader">GRUB</param>
    /// <param name="commands">The runner of the commands</param>
    /// <param name="options">The settings of the installer</param>
    public LinuxInstaller(DiskInventory inventory, PartitionLayout layout, ISystemImage image, GrubBootloader bootloader, ICommandRunner commands, IOptions<InstallerOptions> options)
    {
        this._inventory = inventory;
        this._layout = layout;
        this._image = image;
        this._bootloader = bootloader;
        this._commands = commands;
        this._options = options.Value;
    }

    #endregion

    #region Public methods

    /// <inheritdoc />
    public async Task InstallAsync(Disk disk, IInstallProgress progress, CancellationToken cancellationToken)
    {
        progress.Report(InstallStep.Prepare, 0);
        PartitionPlan plan = this._layout.Plan(disk.Bytes, disk.SectorBytes);
        this._image.Check(plan.Bytes(PartitionRole.SystemA));
        IReadOnlyList<Keyfile> connections = NetworkFile.Read(this._options.NetworkFile).Keyfiles();
        // The kernel gives the name of a disk detached since the choice to the next one attached
        if (!(await this._inventory.ListAsync(cancellationToken)).Contains(disk))
            throw new InvalidOperationException($"{disk.DisplayName} is no longer {disk.Path}");
        progress.Report(InstallStep.Prepare, 1);

        await this._commands.RunAsync("wipefs", ["--all", "--force", disk.Path], cancellationToken);
        await this._commands.RunAsync("sfdisk", ["--wipe", "always", "--wipe-partitions", "always", disk.Path], cancellationToken, plan.SfdiskScript);
        await this._commands.RunAsync("udevadm", ["settle"], cancellationToken);
        Dictionary<PartitionRole, string> devices = Devices(disk, plan);
        progress.Report(InstallStep.Partition, 1);

        await this._commands.RunAsync("mkfs.vfat", ["-F", "32", "-n", "LUXEFI", devices[PartitionRole.Efi]], cancellationToken);
        progress.Report(InstallStep.Format, 0.2);
        await this._commands.RunAsync("mkfs.ext4", ["-F", "-q", "-L", "luxboot", devices[PartitionRole.Boot]], cancellationToken);
        progress.Report(InstallStep.Format, 0.4);
        await this._commands.RunAsync("mkfs.ext4", ["-F", "-q", "-L", "luxdata", devices[PartitionRole.Data]], cancellationToken);
        progress.Report(InstallStep.Format, 1);

        await this._image.WriteAsync(devices[PartitionRole.SystemA], new StepProgress(progress, InstallStep.WriteSystem), cancellationToken);
        await this._image.VerifyAsync(devices[PartitionRole.SystemA], new StepProgress(progress, InstallStep.VerifySystem), cancellationToken);

        await using (Mount efi = await this.MountAsync(devices[PartitionRole.Efi], "efi", cancellationToken))
        await using (Mount boot = await this.MountAsync(devices[PartitionRole.Boot], "boot", cancellationToken))
        {
            await this._bootloader.InstallAsync(disk.Path, efi.Folder, boot.Folder, this._image.GrubConfig, new StepProgress(progress, InstallStep.Bootloader), cancellationToken);
        }

        await using (Mount data = await this.MountAsync(devices[PartitionRole.Data], "data", cancellationToken))
        {
            foreach (Keyfile connection in connections)
                await connection.WriteAsync(Path.Combine(data.Folder, ConnectionsFolder), cancellationToken);
        }
        progress.Report(InstallStep.Network, 1);
    }

    #endregion

    #region Private methods

    /// <summary>
    /// The devices of the partitions the kernel read from the new table, from their numbers in sysfs
    /// </summary>
    /// <param name="disk">The disk</param>
    /// <param name="plan">The table written</param>
    /// <returns>The device of each partition</returns>
    private static Dictionary<PartitionRole, string> Devices(Disk disk, PartitionPlan plan)
    {
        string name = Path.GetFileName(disk.Path);
        Dictionary<int, string> byNumber = Directory.GetDirectories(Path.Combine("/sys/class/block", name), name + "*")
            .Where(folder => File.Exists(Path.Combine(folder, "partition")))
            .ToDictionary(
                folder => int.Parse(File.ReadAllText(Path.Combine(folder, "partition")), CultureInfo.InvariantCulture),
                folder => Path.Combine("/dev", Path.GetFileName(folder)));
        return plan.Partitions.ToDictionary(
            partition => partition.Role,
            partition => byNumber.TryGetValue(partition.Number, out string? device)
                ? device
                : throw new InvalidOperationException($"The kernel shows no partition {partition.Number} of {disk.Path}"));
    }

    /// <summary>
    /// Mounts a partition in a folder of the work directory
    /// </summary>
    /// <param name="device">The partition</param>
    /// <param name="name">The name of the folder</param>
    /// <param name="cancellationToken">Stops the mount</param>
    /// <returns>The mount, which unmounts the partition when disposed</returns>
    private async Task<Mount> MountAsync(string device, string name, CancellationToken cancellationToken)
    {
        string folder = Directory.CreateDirectory(Path.Combine(this._options.WorkDirectory, name)).FullName;
        await this._commands.RunAsync("mount", [device, folder], cancellationToken);
        return new Mount(this._commands, folder);
    }

    #endregion

    #region Nested types

    /// <summary>
    /// A partition mounted in a folder, unmounted when disposed
    /// </summary>
    /// <param name="Commands">The runner of the commands</param>
    /// <param name="Folder">Where the partition is mounted</param>
    private sealed record Mount(ICommandRunner Commands, string Folder) : IAsyncDisposable
    {
        /// <inheritdoc />
        public async ValueTask DisposeAsync() => await this.Commands.RunAsync("umount", [this.Folder], CancellationToken.None);
    }

    #endregion
}
