using System.Text.Json;
using System.Text.Json.Serialization;

namespace LuxOs.Installer.Disks;

/// <summary>
/// The block devices of the machine as lsblk reports them, and the disks among them that Lux OS can be installed on
/// </summary>
public sealed class BlockDeviceReport
{
    #region Fields

    /// <summary>
    /// The devices at the top of the tree: disks, loop devices, optical drives…
    /// </summary>
    private readonly IReadOnlyList<BlockDevice> _devices;

    #endregion

    #region Constructor

    /// <summary>
    /// Reads the output of <c>lsblk --json --bytes</c>
    /// </summary>
    /// <param name="json">The output, with the columns of <see cref="BlockDevice.Columns"/></param>
    public BlockDeviceReport(string json)
    {
        this._devices = JsonSerializer.Deserialize<Output>(json)!.BlockDevices;
    }

    #endregion

    #region Public methods

    /// <summary>
    /// The disks Lux OS can be installed on: the physical, writable disks with a medium, apart from the stick, which
    /// holds <paramref name="stickMount"/>
    /// </summary>
    /// <param name="stickMount">Where the FAT partition of the stick is mounted</param>
    /// <returns>The disks, in the order of lsblk</returns>
    public IReadOnlyList<Disk> Disks(string stickMount) =>
        this._devices
            .Where(device => device is { Type: "disk", ReadOnly: false, Size: > 0 } && device.Subsystems != "block" && !device.Holds(stickMount))
            .Select(device => new Disk(
                device.Path,
                Make(device.Vendor),
                Text(device.Model),
                Text(device.Serial),
                device.Size,
                device.SectorBytes,
                Transport(device.Transport)))
            .ToList();

    #endregion

    #region Private methods

    /// <summary>
    /// A text lsblk reports, without the padding of the device
    /// </summary>
    /// <param name="value">The text</param>
    /// <returns>The text, or <see langword="null"/> when it is empty</returns>
    private static string? Text(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>
    /// The maker of a disk from its vendor: SATA disks report the bus, <c>ATA</c>, and virtual disks the PCI id of
    /// the vendor, as <c>0x1af4</c>; both leave the maker to the model
    /// </summary>
    /// <param name="vendor">The vendor lsblk reports</param>
    /// <returns>The maker, or <see langword="null"/></returns>
    private static string? Make(string? vendor) =>
        Text(vendor) is { } make && make != "ATA" && !make.StartsWith("0x", StringComparison.Ordinal) ? make : null;

    /// <summary>
    /// The bus of a disk
    /// </summary>
    /// <param name="transport">The transport lsblk reports</param>
    /// <returns>The bus</returns>
    private static DiskTransport Transport(string? transport) => transport switch
    {
        "sata" or "ata" => DiskTransport.Sata,
        "nvme" => DiskTransport.Nvme,
        "usb" => DiskTransport.Usb,
        "virtio" => DiskTransport.Virtio,
        _ => DiskTransport.Other,
    };

    #endregion

    #region Nested types

    /// <summary>
    /// The document of lsblk
    /// </summary>
    /// <param name="BlockDevices">The devices at the top of the tree</param>
    private sealed record Output([property: JsonPropertyName("blockdevices")] IReadOnlyList<BlockDevice> BlockDevices);

    #endregion
}
