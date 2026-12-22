using System.Globalization;

namespace LuxOs.Installer.Partitioning;

/// <summary>
/// A partition of the GPT of the system disk
/// </summary>
/// <param name="Number">The number of the partition, from 1</param>
/// <param name="Role">What it holds</param>
/// <param name="FirstSector">Its first logical sector</param>
/// <param name="Sectors">Its length in logical sectors</param>
/// <param name="Type">The GPT type</param>
/// <param name="Uuid">The unique GUID of the partition, its PARTUUID</param>
/// <param name="Name">The GPT name, its PARTLABEL</param>
public sealed record PlannedPartition(int Number, PartitionRole Role, long FirstSector, long Sectors, Guid Type, Guid Uuid, string Name)
{
    /// <summary>
    /// The line of the partition in an sfdisk script
    /// </summary>
    public string SfdiskLine => string.Create(
        CultureInfo.InvariantCulture,
        $"start={this.FirstSector}, size={this.Sectors}, type={this.Type:D}, uuid={this.Uuid:D}, name=\"{this.Name}\"");
}
