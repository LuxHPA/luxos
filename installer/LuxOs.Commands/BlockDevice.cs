using System.Text.Json;
using System.Text.Json.Serialization;

namespace LuxOs.Commands;

/// <summary>
/// A block device as <c>lsblk</c> describes it in JSON, with the devices it holds, as the partitions of a disk; a column
/// lsblk was not asked for has no value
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
/// <param name="FileSystem">The type of the filesystem, as <c>ext4</c></param>
/// <param name="Label">The label of the filesystem</param>
/// <param name="Uuid">The identifier of the filesystem</param>
/// <param name="PartitionLabel">The label of the partition</param>
/// <param name="Link">The name under <c>/dev/disk/by-id</c></param>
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
    [property: JsonPropertyName("fstype")] string? FileSystem,
    [property: JsonPropertyName("label")] string? Label,
    [property: JsonPropertyName("uuid")] string? Uuid,
    [property: JsonPropertyName("partlabel")] string? PartitionLabel,
    [property: JsonPropertyName("id-link")] string? Link,
    [property: JsonPropertyName("mountpoints")] IReadOnlyList<string?>? MountPoints,
    [property: JsonPropertyName("children")] IReadOnlyList<BlockDevice>? Children)
{
    #region Public methods

    /// <summary>
    /// The arguments with which <c>lsblk</c> writes what <see cref="Read"/> reads
    /// </summary>
    /// <param name="columns">The columns, separated by commas</param>
    /// <returns>The arguments</returns>
    public static IReadOnlyList<string> Arguments(string columns) => ["--json", "--bytes", "--output", columns];

    /// <summary>
    /// Reads the output of <c>lsblk</c>
    /// </summary>
    /// <param name="json">The output</param>
    /// <returns>The devices at the top of the tree, in the order of lsblk: disks, loop devices, optical drives…</returns>
    public static IReadOnlyList<BlockDevice> Read(string json) => JsonSerializer.Deserialize<Report>(json)!.BlockDevices;

    /// <summary>
    /// A text lsblk reports, without the padding of the device
    /// </summary>
    /// <param name="value">The text</param>
    /// <returns>The text, or <see langword="null"/> when it is empty</returns>
    public static string? Text(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>
    /// Whether the device, or a device it holds, is mounted on <paramref name="mountPoint"/>
    /// </summary>
    /// <param name="mountPoint">The mount point</param>
    /// <returns>Whether it holds the mount</returns>
    public bool Holds(string mountPoint) => this.Tree.Any(device => device.MountPoints?.Contains(mountPoint) == true);

    #endregion

    #region Properties

    /// <summary>
    /// The device and those it holds, at every depth
    /// </summary>
    public IEnumerable<BlockDevice> Tree => [this, .. (this.Children ?? []).SelectMany(child => child.Tree)];

    /// <summary>
    /// The maker from the vendor, when it names one: SATA disks report the bus, <c>ATA</c>, which leaves the maker to the
    /// model, and virtual disks the PCI id of the vendor, as <c>0x1af4</c>
    /// </summary>
    public string? Maker => Text(this.Vendor) is { } maker and not "ATA" && !maker.StartsWith("0x", StringComparison.Ordinal) ? maker : null;

    #endregion

    #region Nested types

    /// <summary>
    /// The document of lsblk
    /// </summary>
    /// <param name="BlockDevices">The devices at the top of the tree</param>
    private sealed record Report([property: JsonPropertyName("blockdevices")] IReadOnlyList<BlockDevice> BlockDevices);

    #endregion
}
