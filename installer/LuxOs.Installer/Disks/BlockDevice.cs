using System.Text.Json.Serialization;

namespace LuxOs.Installer.Disks;

/// <summary>
/// A block device as <c>lsblk --json --bytes</c> describes it, with the devices it holds, as the partitions of a disk
/// </summary>
/// <param name="Name">The kernel name, as <c>sda</c></param>
/// <param name="Path">The device, as <c>/dev/sda</c></param>
/// <param name="Type">The kind of device: <c>disk</c>, <c>part</c>, <c>loop</c>, <c>rom</c>…</param>
/// <param name="Size">The size in bytes</param>
/// <param name="ReadOnly">The device cannot be written</param>
/// <param name="Transport">The bus, as <c>sata</c>, <c>nvme</c> or <c>usb</c></param>
/// <param name="Subsystems">The chain of kernel subsystems, as <c>block:scsi:pci</c>; just <c>block</c> for a virtual device</param>
/// <param name="Vendor">The vendor the device reports</param>
/// <param name="Model">The model</param>
/// <param name="Serial">The serial number</param>
/// <param name="SectorBytes">The size of a logical sector</param>
/// <param name="MountPoints">Where the device is mounted</param>
/// <param name="Children">The devices it holds</param>
public sealed record BlockDevice(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("size")] long Size,
    [property: JsonPropertyName("ro")] bool ReadOnly,
    [property: JsonPropertyName("tran")] string? Transport,
    [property: JsonPropertyName("subsystems")] string? Subsystems,
    [property: JsonPropertyName("vendor")] string? Vendor,
    [property: JsonPropertyName("model")] string? Model,
    [property: JsonPropertyName("serial")] string? Serial,
    [property: JsonPropertyName("log-sec")] int SectorBytes,
    [property: JsonPropertyName("mountpoints")] IReadOnlyList<string?>? MountPoints,
    [property: JsonPropertyName("children")] IReadOnlyList<BlockDevice>? Children)
{
    #region Constants

    /// <summary>
    /// The columns of <c>lsblk</c> the record reads
    /// </summary>
    public const string Columns = "NAME,PATH,TYPE,SIZE,RO,TRAN,SUBSYSTEMS,VENDOR,MODEL,SERIAL,LOG-SEC,MOUNTPOINTS";

    #endregion

    #region Public methods

    /// <summary>
    /// Whether the device, or a device it holds, is mounted on <paramref name="mountPoint"/>
    /// </summary>
    /// <param name="mountPoint">The mount point</param>
    /// <returns>Whether it holds the mount</returns>
    public bool Holds(string mountPoint) =>
        this.MountPoints?.Contains(mountPoint) == true || this.Children?.Any(child => child.Holds(mountPoint)) == true;

    #endregion
}
