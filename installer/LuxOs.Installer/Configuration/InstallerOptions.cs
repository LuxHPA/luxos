namespace LuxOs.Installer.Configuration;

/// <summary>
/// The settings of the installer, in the section <c>Installer</c> of the configuration
/// </summary>
public sealed class InstallerOptions
{
    #region Constants

    /// <summary>
    /// The section of the configuration
    /// </summary>
    public const string Section = "Installer";

    #endregion

    #region Properties

    /// <summary>
    /// Where the medium of the stick, the ISO 9660 file system the live system started from, is mounted; the disk that
    /// holds it is the stick
    /// </summary>
    public string MediumMount { get; set; } = "/run/luxos/medium";

    /// <summary>
    /// Where the FAT partition of the stick, with the network file, is mounted
    /// </summary>
    public string StickMount { get; set; } = "/run/luxos/stick";

    /// <summary>
    /// The network file, on the FAT partition of the stick
    /// </summary>
    public string NetworkFile => Path.Combine(this.StickMount, "network.txt");

    /// <summary>
    /// The smallest disk Lux OS installs on, in bytes
    /// </summary>
    public long MinimumDiskBytes { get; set; } = 16_000_000_000;

    /// <summary>
    /// The raw image of a system slot; its SHA-256 is in the file of the same name with <c>.sha256</c> added
    /// </summary>
    public string SlotImage => Path.Combine(this.MediumMount, "luxos-slot.raw");

    /// <summary>
    /// The GRUB configuration that goes on the boot partition
    /// </summary>
    public string GrubConfig => Path.Combine(this.MediumMount, "grub.cfg");

    /// <summary>
    /// Where the partitions of the disk being installed are mounted
    /// </summary>
    public string WorkDirectory { get; set; } = "/run/luxos-installer";

    #endregion
}
