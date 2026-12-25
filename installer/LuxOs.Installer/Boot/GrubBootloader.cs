using LuxOs.Installer.Commands;

namespace LuxOs.Installer.Boot;

/// <summary>
/// GRUB on the system disk, for both firmwares: for the BIOS its core in the BIOS boot partition, for UEFI its image
/// in the EFI partition, under the removable path <c>EFI/BOOT/BOOTX64.EFI</c> and under <c>EFI/luxos</c>, registered in
/// the firmware when the stick started with UEFI. Both load their modules and the configuration from the boot partition,
/// where the environment of GRUB starts with system slot A as the only bootable slot
/// </summary>
public sealed class GrubBootloader
{
    #region Static fields

    /// <summary>
    /// The first environment of GRUB, in the variables of RAUC: slot A first and bootable, not yet tried; slot B empty
    /// </summary>
    private static readonly string[] s_firstEnvironment = ["ORDER=A B", "A_OK=1", "A_TRY=0", "B_OK=0", "B_TRY=0"];

    #endregion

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
    /// Installs GRUB, its configuration and its environment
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
        string[] named = ["--target=x86_64-efi", efi, boot, "--bootloader-id=luxos"];
        string[] unlisted = [.. named, "--no-nvram"];
        try
        {
            await this._commands.RunAsync("grub-install", Directory.Exists("/sys/firmware/efi") ? named : unlisted, cancellationToken);
        }
        catch (CommandException)
        {
            // A firmware with a full or read-only NVRAM starts the disk from the removable path above
            await this._commands.RunAsync("grub-install", unlisted, cancellationToken);
        }
        File.Copy(config, Path.Combine(bootMount, "grub", "grub.cfg"), overwrite: true);
        string environment = Path.Combine(bootMount, "grub", "grubenv");
        await this._commands.RunAsync("grub-editenv", [environment, "create"], cancellationToken);
        await this._commands.RunAsync("grub-editenv", [environment, "set", .. s_firstEnvironment], cancellationToken);
        progress.Report(1);
    }

    #endregion
}
