namespace LuxOs.Installer.Disks;

/// <summary>
/// The bus a disk is attached to
/// </summary>
public enum DiskTransport
{
    /// <summary>
    /// A bus the installer does not name
    /// </summary>
    Other,

    /// <summary>
    /// SATA, or the parallel ATA before it
    /// </summary>
    Sata,

    /// <summary>
    /// NVMe
    /// </summary>
    Nvme,

    /// <summary>
    /// USB
    /// </summary>
    Usb,

    /// <summary>
    /// The paravirtual disk of a virtual machine
    /// </summary>
    Virtio,
}
