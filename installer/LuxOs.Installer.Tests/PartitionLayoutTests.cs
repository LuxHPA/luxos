using LuxOs.Installer.Partitioning;

namespace LuxOs.Installer.Tests;

public sealed class PartitionLayoutTests
{
    private const long MiB = 1024 * 1024;

    private const long MinimumDiskBytes = 32_000_000_000;

    private static readonly PartitionLayout s_layout = new PartitionLayout(MinimumDiskBytes);

    [Theory]
    [InlineData(32_000_000_000, 512)]
    [InlineData(500_107_862_016, 512)]
    [InlineData(1_000_204_886_016, 512)]
    [InlineData(4_000_787_030_016, 4096)]
    public void PlansTheFixedPartitionsAndTheDataOnTheRestAlignedToTheMiB(long diskBytes, int sectorBytes)
    {
        PartitionPlan plan = s_layout.Plan(diskBytes, sectorBytes);

        Assert.Equal(
            [PartitionRole.BiosBoot, PartitionRole.Efi, PartitionRole.Boot, PartitionRole.SystemA, PartitionRole.SystemB, PartitionRole.Data],
            plan.Partitions.Select(partition => partition.Role));
        Assert.Equal([1, 2, 3, 4, 5, 6], plan.Partitions.Select(partition => partition.Number));
        Assert.Equal([1 * MiB, 256 * MiB, 64 * MiB, 4096 * MiB, 4096 * MiB], plan.Partitions.SkipLast(1).Select(partition => partition.Sectors * sectorBytes));

        Assert.Equal(MiB, plan.Partitions[0].FirstSector * sectorBytes);
        foreach (PlannedPartition partition in plan.Partitions)
        {
            Assert.Equal(0, partition.FirstSector * sectorBytes % MiB);
            Assert.Equal(0, partition.Sectors * sectorBytes % MiB);
        }
        for (int i = 1; i < plan.Partitions.Count; i++)
            Assert.Equal(plan.Partitions[i - 1].FirstSector + plan.Partitions[i - 1].Sectors, plan.Partitions[i].FirstSector);

        // The data partition ends before the backup GPT, less than a MiB from it
        long dataEnd = (plan[PartitionRole.Data].FirstSector + plan[PartitionRole.Data].Sectors) * sectorBytes;
        long backupGpt = diskBytes - sectorBytes - 128 * 128;
        Assert.InRange(backupGpt - dataEnd, 0, MiB - 1);
    }

    [Fact]
    public void GivesEveryPartitionItsOwnPartuuid()
    {
        PartitionPlan first = s_layout.Plan(MinimumDiskBytes, 512);
        PartitionPlan second = s_layout.Plan(MinimumDiskBytes, 512);

        Assert.Equal(12, first.Partitions.Concat(second.Partitions).Select(partition => partition.Uuid).Distinct().Count());
    }

    [Fact]
    public void WritesTheSfdiskScriptWithTypesPartuuidsAndNames()
    {
        PartitionPlan plan = s_layout.Plan(MinimumDiskBytes, 512);
        PlannedPartition efi = plan[PartitionRole.Efi];

        string[] lines = plan.SfdiskScript.Split('\n');

        Assert.Equal(["label: gpt", "unit: sectors", string.Empty], lines[..3]);
        Assert.Equal($"start=4096, size=524288, type=c12a7328-f81f-11d2-ba4b-00a0c93ec93b, uuid={efi.Uuid:D}, name=\"luxefi\"", lines[4]);
        Assert.Equal("name=\"luxdata\"", lines[8].Split(", ")[^1]);
    }

    [Fact]
    public void RejectsADiskSmallerThanTheMinimum()
    {
        Assert.True(s_layout.Fits(MinimumDiskBytes));
        Assert.False(s_layout.Fits(MinimumDiskBytes - 1));
        Assert.False(s_layout.Fits(15_502_147_584));
        Assert.Throws<ArgumentOutOfRangeException>(() => s_layout.Plan(15_502_147_584, 512));
    }

    [Fact]
    public void RejectsAMinimumThatLeavesLessThanAGibibyteOfData()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new PartitionLayout(8 * 1024 * MiB));
        PartitionPlan plan = new PartitionLayout(PartitionLayout.SmallestDiskBytes).Plan(PartitionLayout.SmallestDiskBytes, 512);
        Assert.Equal(1024 * MiB, plan.Bytes(PartitionRole.Data));
    }
}
