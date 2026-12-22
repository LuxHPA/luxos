namespace LuxOs.Installer.Partitioning;

/// <summary>
/// The layout of the system disk: BIOS boot 1 MiB, EFI 256 MiB, boot 64 MiB, system A and B 4 GiB each, data on the
/// rest, every partition starting and ending on a MiB. The data partition takes what the others leave, up to the
/// backup GPT at the end of the disk
/// </summary>
public sealed class PartitionLayout
{
    #region Constants

    /// <summary>
    /// A mebibyte, the alignment of the partitions
    /// </summary>
    private const long MiB = 1024 * 1024;

    /// <summary>
    /// The size of the partition entries of a GPT: 128 entries of 128 bytes
    /// </summary>
    private const long EntryArrayBytes = 128 * 128;

    /// <summary>
    /// The smallest data partition, in MiB
    /// </summary>
    private const long MinimumDataMiB = 1024;

    #endregion

    #region Static fields

    /// <summary>
    /// The partitions before the data, with their GPT type, name and size in MiB
    /// </summary>
    private static readonly (PartitionRole Role, Guid Type, string Name, long MiB)[] s_fixed =
    [
        (PartitionRole.BiosBoot, BiosBootType, "luxbios", 1),
        (PartitionRole.Efi, EfiType, "luxefi", 256),
        (PartitionRole.Boot, LinuxType, "luxboot", 64),
        (PartitionRole.SystemA, LinuxType, "luxsystem-a", 4096),
        (PartitionRole.SystemB, LinuxType, "luxsystem-b", 4096),
    ];

    #endregion

    #region Fields

    /// <summary>
    /// The smallest disk the layout is written on
    /// </summary>
    private readonly long _minimumDiskBytes;

    #endregion

    #region Constructor

    /// <summary>
    /// Creates the layout
    /// </summary>
    /// <param name="minimumDiskBytes">The smallest disk Lux OS installs on; it leaves at least 1 GiB of data</param>
    public PartitionLayout(long minimumDiskBytes)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(minimumDiskBytes, SmallestDiskBytes);
        this._minimumDiskBytes = minimumDiskBytes;
    }

    #endregion

    #region Public methods

    /// <summary>
    /// Whether a disk is large enough for Lux OS
    /// </summary>
    /// <param name="diskBytes">The size of the disk</param>
    /// <returns>Whether it fits</returns>
    public bool Fits(long diskBytes) => diskBytes >= this._minimumDiskBytes;

    /// <summary>
    /// Plans the partitions of a disk, each with a new PARTUUID
    /// </summary>
    /// <param name="diskBytes">The size of the disk</param>
    /// <param name="sectorBytes">The size of a logical sector of the disk</param>
    /// <returns>The plan</returns>
    /// <exception cref="ArgumentOutOfRangeException">The disk is smaller than the minimum</exception>
    public PartitionPlan Plan(long diskBytes, int sectorBytes)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(diskBytes, this._minimumDiskBytes);
        long sectorsPerMiB = MiB / sectorBytes;
        long diskSectors = diskBytes / sectorBytes;
        // The backup GPT takes the last sector, its header, and the entries before it
        long dataEnd = (diskSectors - 1 - EntryArrayBytes / sectorBytes) / sectorsPerMiB * sectorsPerMiB;

        List<PlannedPartition> partitions = [];
        long next = sectorsPerMiB;
        foreach ((PartitionRole role, Guid type, string name, long mebibytes) in s_fixed)
        {
            partitions.Add(new PlannedPartition(partitions.Count + 1, role, next, mebibytes * sectorsPerMiB, type, Guid.NewGuid(), name));
            next += mebibytes * sectorsPerMiB;
        }
        partitions.Add(new PlannedPartition(partitions.Count + 1, PartitionRole.Data, next, dataEnd - next, LinuxType, Guid.NewGuid(), "luxdata"));
        return new PartitionPlan(sectorBytes, partitions);
    }

    #endregion

    #region Properties

    /// <summary>
    /// The smallest disk the layout fits on: the first MiB, the fixed partitions, 1 GiB of data and the backup GPT
    /// </summary>
    public static long SmallestDiskBytes => (1 + s_fixed.Sum(partition => partition.MiB) + MinimumDataMiB + 1) * MiB;

    /// <summary>
    /// The GPT type of the BIOS boot partition
    /// </summary>
    private static Guid BiosBootType => new Guid("21686148-6449-6e6f-744e-656564454649");

    /// <summary>
    /// The GPT type of the EFI system partition
    /// </summary>
    private static Guid EfiType => new Guid("c12a7328-f81f-11d2-ba4b-00a0c93ec93b");

    /// <summary>
    /// The GPT type of a Linux file system
    /// </summary>
    private static Guid LinuxType => new Guid("0fc63daf-8483-4772-8e79-3d69d8477de4");

    #endregion
}
