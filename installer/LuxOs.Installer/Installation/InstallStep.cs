namespace LuxOs.Installer.Installation;

/// <summary>
/// The steps of an installation, in their order
/// </summary>
public enum InstallStep
{
    /// <summary>
    /// The plan of the partitions, the system and the network file are checked before the disk is touched
    /// </summary>
    Prepare,

    /// <summary>
    /// The disk is wiped and partitioned
    /// </summary>
    Partition,

    /// <summary>
    /// The file systems are created
    /// </summary>
    Format,

    /// <summary>
    /// The system is written into slot A
    /// </summary>
    WriteSystem,

    /// <summary>
    /// Slot A is read back and compared with the system
    /// </summary>
    VerifySystem,

    /// <summary>
    /// GRUB is installed for the BIOS and UEFI
    /// </summary>
    Bootloader,

    /// <summary>
    /// The network of the stick is copied onto the data partition
    /// </summary>
    Network,
}
