using LuxOs.Commands;

namespace LuxOs.Installer.Disks;

/// <summary>
/// The block devices of the machine as lsblk reports them, and the disks among them that Lux OS can be installed on
/// </summary>
public sealed class BlockDeviceReport
{
    #region Constants

    /// <summary>
    /// The columns of <c>lsblk</c> the report needs
    /// </summary>
    public const string Columns = "NAME,PATH,TYPE,SIZE,RO,TRAN,SUBSYSTEMS,VENDOR,MODEL,SERIAL,LOG-SEC,MOUNTPOINTS";

    #endregion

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
    /// <param name="json">The output, with the columns of <see cref="Columns"/></param>
    public BlockDeviceReport(string json)
    {
        this._devices = BlockDevice.Read(json);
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
                // SATA disks report the bus as their vendor, which leaves the maker to the model
                device.Maker == "ATA" ? null : device.Maker,
                BlockDevice.Text(device.Model),
                BlockDevice.Text(device.Serial),
                device.Size,
                device.SectorBytes,
                Transport(device.Transport)))
            .ToList();

    #endregion

    #region Private methods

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
}
