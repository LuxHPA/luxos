using LuxOs.Installer.Commands;

namespace LuxOs.Installer.Boot;

/// <summary>
/// GRUB on the system disk, for both firmwares: for the BIOS its core in the BIOS boot partition, for UEFI its image
/// in the EFI partition, under the removable path <c>EFI/BOOT/BOOTX64.EFI</c> and under <c>EFI/luxos</c>, registered in
/// the firmware when the stick started with UEFI. Both load their modules and the configuration from the boot partition
/// </summary>
public sealed class GrubBootloader
{
    #region Fields

    /// <summary>
    /// The runner of the commands
    /// </summary>
    private readonly ICommandRunner _commands;

    #endregion

    #region Constructor

    /// <summary>
    /// Creates the boot loader
    /// </summary>
    /// <param name="commands">The runner of the commands</param>
    public GrubBootloader(ICommandRunner commands)
    {
        this._commands = commands;
    }

    #endregion

    #region Public methods

    /// <summary>
    /// Installs GRUB and its configuration
    /// </summary>
    /// <param name="disk">The system disk</param>
    /// <param name="efiMount">Where the EFI partition is mounted</param>
    /// <param name="bootMount">Where the boot partition is mounted</param>
    /// <param name="config">The GRUB configuration</param>
    /// <param name="progress">The share done, 0 to 1</param>
    /// <param name="cancellationToken">Stops the installation</param>
    /// <returns>A task that completes when GRUB is installed</returns>
    public async Task InstallAsync(string disk, string efiMount, string bootMount, string config, IProgress<double> progress, CancellationToken cancellationToken)
    {
        string boot = $"--boot-directory={bootMount}";
        string efi = $"--efi-directory={efiMount}";
        await this._commands.RunAsync("grub-install", ["--target=i386-pc", boot, disk], cancellationToken);
        progress.Report(0.4);
        await this._commands.RunAsync("grub-install", ["--target=x86_64-efi", efi, boot, "--removable", "--no-nvram"], cancellationToken);
        progress.Report(0.7);
        await this._commands.RunAsync(
            "grub-install",
            ["--target=x86_64-efi", efi, boot, "--bootloader-id=luxos", .. Directory.Exists("/sys/firmware/efi") ? Array.Empty<string>() : ["--no-nvram"]],
            cancellationToken);
        File.Copy(config, Path.Combine(bootMount, "grub", "grub.cfg"), overwrite: true);
        progress.Report(1);
    }

    #endregion
}
