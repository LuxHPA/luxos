using LuxOs.Commands;

namespace LuxOs.Panel.Storage;

/// <summary>
/// A disk of the host that can hold music: not the disk of the system
/// </summary>
/// <param name="Path">Its device, as <c>/dev/sdb</c></param>
/// <param name="StablePath">Its path that survives a change of the order of the disks, under <c>/dev/disk/by-id</c></param>
/// <param name="Model">Its maker and model</param>
/// <param name="Serial">Its serial number</param>
/// <param name="SizeBytes">Its size</param>
/// <param name="Transport">How it is attached, as lsblk names it: <c>sata</c>, <c>nvme</c>, <c>usb</c>; none when lsblk does not tell</param>
/// <param name="Volumes">The filesystems on it, on its partitions or on the whole disk</param>
/// <param name="System">Whether it is the disk of the system, which holds no music of its own</param>
public sealed record Disk(string Path, string StablePath, string Model, string? Serial, long SizeBytes, string? Transport, IReadOnlyList<Volume> Volumes, bool System = false)
{
    #region Properties

    /// <summary>
    /// Whether it is attached by USB
    /// </summary>
    public bool Usb => this.Transport == "usb";

    /// <summary>
    /// What it holds that is not used as it is, as the member of a ZFS pool or an encrypted partition: the label and the
    /// type of each
    /// </summary>
    public IReadOnlyList<string> OtherContents { get; init; } = [];

    /// <summary>
    /// The disk itself, whatever name the kernel gives it: a disk without a stable path of its own is told by its model,
    /// serial number and size too
    /// </summary>
    public string Identity => string.Join(' ', this.StablePath, this.Model, this.Serial, this.SizeBytes);

    /// <summary>
    /// What tells it apart when it is chosen: its serial number, its connection by USB and what it holds
    /// </summary>
    public IEnumerable<string> Details =>
    [
        .. this.Serial is string serial ? [serial] : Array.Empty<string>(),
        .. this.Usb ? ["USB"] : Array.Empty<string>(),
        .. this.Volumes.Select(volume => $"{volume.Label ?? volume.Path} {volume.FileSystem}"),
        .. this.OtherContents,
    ];

    #endregion
}

/// <summary>
/// A filesystem on a disk
/// </summary>
/// <param name="Path">Its device, as <c>/dev/sdb1</c></param>
/// <param name="FileSystem">Its type, as lsblk names it: <c>ext4</c>, <c>ntfs</c>, <c>exfat</c>, ...</param>
/// <param name="Label">Its label</param>
/// <param name="Uuid">Its identifier, which finds it whatever the order of the disks</param>
/// <param name="SizeBytes">Its size</param>
public sealed record Volume(string Path, string FileSystem, string? Label, string Uuid, long SizeBytes)
{
    #region Static fields

    /// <summary>
    /// The filesystems used as they are, with the type the kernel mounts each as
    /// </summary>
    private static readonly IReadOnlyDictionary<string, string> s_mountTypes = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["ext4"] = "ext4",
        ["ext3"] = "ext3",
        ["ext2"] = "ext2",
        ["xfs"] = "xfs",
        ["btrfs"] = "btrfs",
        ["ntfs"] = "ntfs3",
        ["exfat"] = "exfat",
        ["vfat"] = "vfat",
    };

    #endregion

    #region Public methods

    /// <summary>
    /// Whether a filesystem can be used as it is
    /// </summary>
    /// <param name="fileSystem">The type, as lsblk names it</param>
    /// <returns>Whether the kernel of the host mounts it</returns>
    public static bool Usable(string fileSystem) => s_mountTypes.ContainsKey(fileSystem);

    #endregion

    #region Properties

    /// <summary>
    /// The type the kernel mounts the filesystem as
    /// </summary>
    public string MountType => s_mountTypes[this.FileSystem];

    #endregion
}

/// <summary>
/// The disks of the host as <c>lsblk</c> describes them in JSON
/// </summary>
public static class DiskListing
{
    #region Constants

    /// <summary>
    /// The columns lsblk writes, which <see cref="Parse"/> reads
    /// </summary>
    public const string Columns = "NAME,PATH,TYPE,SIZE,MODEL,VENDOR,SERIAL,TRAN,FSTYPE,LABEL,UUID,PARTLABEL,MOUNTPOINTS,ID-LINK";

    /// <summary>
    /// The label of the data partition of the system disk
    /// </summary>
    public const string DataPartitionLabel = "luxdata";

    #endregion

    #region Public methods

    /// <summary>
    /// The disks that can hold music, from the output of <c>lsblk</c> with the <see cref="Columns"/>: whole disks with
    /// their usable filesystems; the system disk, the one with the data partition, is left out, as the disks in use as
    /// the root of the host, the optical drives, the loop and RAM devices and the boot areas of an eMMC
    /// </summary>
    /// <param name="json">The output</param>
    /// <param name="withSystem">Whether the system disk is listed too, without its filesystems</param>
    /// <returns>The disks, in the order of lsblk</returns>
    public static IReadOnlyList<Disk> Parse(string json, bool withSystem = false)
    {
        List<Disk> disks = [];
        foreach (BlockDevice device in BlockDevice.Read(json))
        {
            if (device.Type != "disk" || device.Name.StartsWith("zram", StringComparison.Ordinal) || IsBootArea(device.Name))
                continue;
            bool system = device.Holds("/") || device.Tree.Any(member => BlockDevice.Text(member.PartitionLabel) == DataPartitionLabel);
            if (system && !withSystem)
                continue;

            List<Volume> volumes = [];
            List<string> others = [];
            foreach (BlockDevice member in system ? [] : device.Tree)
            {
                string? label = BlockDevice.Text(member.Label);
                if (BlockDevice.Text(member.FileSystem) is not string type)
                    continue;
                if (!Volume.Usable(type))
                    others.Add($"{label ?? member.Path} {(type == "zfs_member" ? "ZFS" : type)}");
                else if (BlockDevice.Text(member.Uuid) is string uuid)
                    volumes.Add(new Volume(member.Path, type, label, uuid, member.Size));
            }
            string model = string.Join(' ', new[] { device.Maker, BlockDevice.Text(device.Model) }.OfType<string>());
            disks.Add(new Disk(
                device.Path,
                BlockDevice.Text(device.Link) is string link ? $"/dev/disk/by-id/{link}" : device.Path,
                model.Length > 0 ? model : device.Name,
                BlockDevice.Text(device.Serial),
                device.Size,
                BlockDevice.Text(device.Transport),
                volumes,
                system)
            {
                OtherContents = others,
            });
        }
        return disks;
    }

    #endregion

    #region Private methods

    /// <summary>
    /// Whether a device is a boot area of an eMMC, which the kernel shows next to the disk it belongs to, as
    /// <c>mmcblk0boot0</c>
    /// </summary>
    /// <param name="name">The kernel name of the device</param>
    /// <returns>Whether it is one</returns>
    private static bool IsBootArea(string name) => name.StartsWith("mmcblk", StringComparison.Ordinal) && name.Contains("boot", StringComparison.Ordinal);

    #endregion
}
