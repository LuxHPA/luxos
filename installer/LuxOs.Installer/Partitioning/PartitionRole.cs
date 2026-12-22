namespace LuxOs.Installer.Partitioning;

/// <summary>
/// What a partition of the system disk holds, in the order of the disk
/// </summary>
public enum PartitionRole
{
    /// <summary>
    /// The core of GRUB for the BIOS
    /// </summary>
    BiosBoot,

    /// <summary>
    /// The EFI system partition, FAT, with GRUB for UEFI
    /// </summary>
    Efi,

    /// <summary>
    /// The boot partition, ext4, with the configuration and the environment of GRUB
    /// </summary>
    Boot,

    /// <summary>
    /// System slot A, raw
    /// </summary>
    SystemA,

    /// <summary>
    /// System slot B, raw
    /// </summary>
    SystemB,

    /// <summary>
    /// The data partition, ext4, on the rest of the disk
    /// </summary>
    Data,
}
