namespace LuxOs.Installer.Partitioning;

/// <summary>
/// The GPT of a system disk, partition by partition
/// </summary>
/// <param name="SectorBytes">The size of a logical sector of the disk</param>
/// <param name="Partitions">The partitions, in the order of the disk</param>
public sealed record PartitionPlan(int SectorBytes, IReadOnlyList<PlannedPartition> Partitions)
{
    #region Public methods

    /// <summary>
    /// The partition that holds <paramref name="role"/>
    /// </summary>
    /// <param name="role">What the partition holds</param>
    /// <returns>The partition</returns>
    public PlannedPartition this[PartitionRole role] => this.Partitions.Single(partition => partition.Role == role);

    /// <summary>
    /// The size of a partition
    /// </summary>
    /// <param name="role">What the partition holds</param>
    /// <returns>Its size in bytes</returns>
    public long Bytes(PartitionRole role) => this[role].Sectors * this.SectorBytes;

    #endregion

    #region Properties

    /// <summary>
    /// The script that makes sfdisk write the table
    /// </summary>
    public string SfdiskScript => string.Join('\n', ["label: gpt", "unit: sectors", string.Empty, .. this.Partitions.Select(partition => partition.SfdiskLine)]) + "\n";

    #endregion
}
