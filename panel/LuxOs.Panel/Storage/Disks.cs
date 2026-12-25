using System.Text.Json;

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
    public static bool Usable(string? fileSystem) => fileSystem is not null && s_mountTypes.ContainsKey(fileSystem);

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
    /// The disks that can hold music, from the output of <c>lsblk -J -b -o <see cref="Columns"/></c>: whole disks with
    /// their usable filesystems; the system disk, the one with the data partition, is left out, as the disks in use as
    /// the root of the host, the optical drives, the loop and RAM devices and the boot areas of an eMMC
    /// </summary>
    /// <param name="json">The output</param>
    /// <param name="withSystem">Whether the system disk is listed too, without its filesystems</param>
    /// <returns>The disks, in the order of lsblk</returns>
    public static IReadOnlyList<Disk> Parse(string json, bool withSystem = false)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        List<Disk> disks = [];
        foreach (JsonElement device in document.RootElement.GetProperty("blockdevices").EnumerateArray())
        {
            string name = Text(device, "name")!;
            if (Text(device, "type") != "disk" || name.StartsWith("zram", StringComparison.Ordinal) || IsBootArea(name))
                continue;
            List<JsonElement> members = [device, .. Children(device)];
            bool system = members.Any(member => Text(member, "partlabel") == DataPartitionLabel || MountPoints(member).Contains("/"));
            if (system && !withSystem)
                continue;

            List<Volume> volumes = system ? [] : members
                .Where(member => Volume.Usable(Text(member, "fstype")) && Text(member, "uuid") is not null)
                .Select(member => new Volume(Text(member, "path")!, Text(member, "fstype")!, Text(member, "label"), Text(member, "uuid")!, Size(member)))
                .ToList();
            string path = Text(device, "path")!;
            // virtio disks report the PCI vendor id ("0x1af4") as vendor, which names nothing to a person
            string model = string.Join(' ', new[] { Text(device, "vendor"), Text(device, "model") }
                .Where(part => !string.IsNullOrWhiteSpace(part) && !part.Trim().StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                .Select(part => part!.Trim()));
            disks.Add(new Disk(
                path,
                Text(device, "id-link") is string link ? $"/dev/disk/by-id/{link}" : path,
                model.Length > 0 ? model : name,
                Text(device, "serial"),
                Size(device),
                Text(device, "tran"),
                volumes,
                system)
            {
                OtherContents = system ? [] : members
                    .Where(member => Text(member, "fstype") is string type && !Volume.Usable(type))
                    .Select(member => $"{Text(member, "label") ?? Text(member, "path")} {(Text(member, "fstype") == "zfs_member" ? "ZFS" : Text(member, "fstype"))}")
                    .ToList(),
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

    /// <summary>
    /// A text column of a device
    /// </summary>
    /// <param name="device">The device</param>
    /// <param name="column">The column, in lower case</param>
    /// <returns>The text, or <see langword="null"/> when empty</returns>
    private static string? Text(JsonElement device, string column) =>
        device.TryGetProperty(column, out JsonElement value) && value.ValueKind == JsonValueKind.String && value.GetString()!.Trim().Length > 0
            ? value.GetString()!.Trim()
            : null;

    /// <summary>
    /// The size of a device in bytes
    /// </summary>
    /// <param name="device">The device</param>
    /// <returns>The size</returns>
    private static long Size(JsonElement device) => device.GetProperty("size").GetInt64();

    /// <summary>
    /// The partitions and other devices on a device, at every depth
    /// </summary>
    /// <param name="device">The device</param>
    /// <returns>The devices under it</returns>
    private static IEnumerable<JsonElement> Children(JsonElement device) =>
        device.TryGetProperty("children", out JsonElement children)
            ? children.EnumerateArray().SelectMany(child => (JsonElement[])[child, .. Children(child)])
            : [];

    /// <summary>
    /// Where a device is mounted
    /// </summary>
    /// <param name="device">The device</param>
    /// <returns>The mount points</returns>
    private static IEnumerable<string> MountPoints(JsonElement device) =>
        device.TryGetProperty("mountpoints", out JsonElement points) && points.ValueKind == JsonValueKind.Array
            ? points.EnumerateArray().Where(point => point.ValueKind == JsonValueKind.String).Select(point => point.GetString()!)
            : [];

    #endregion
}
