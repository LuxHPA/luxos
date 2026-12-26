using LuxOs.Installer.Disks;

namespace LuxOs.Installer.Tests;

public sealed class BlockDeviceReportTests
{
    private const string MediumMount = "/run/luxos/medium";

    private static BlockDeviceReport Sample(string name) => new BlockDeviceReport(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Samples", name)));

    [Fact]
    public void ListsThePhysicalDisksWithoutTheStickTheOpticalDriveAndZram()
    {
        IReadOnlyList<Disk> disks = Sample("lsblk-desktop.json").Disks(MediumMount);

        Assert.Equal(["/dev/sda", "/dev/sdb", "/dev/sdd", "/dev/nvme0n1"], disks.Select(disk => disk.Path));
    }

    [Fact]
    public void ReadsMakeModelSerialSizeSectorAndTransport()
    {
        IReadOnlyList<Disk> disks = Sample("lsblk-desktop.json").Disks(MediumMount);

        Assert.Equal(new Disk("/dev/sda", null, "Samsung SSD 870 EVO 500GB", "S6PXNM0T412345K", 500107862016, 512, DiskTransport.Sata), disks[0]);
        Assert.Equal(new Disk("/dev/sdd", "Kingston", "DataTraveler 3.0", "E0D55EA574C1F380A9930B2C", 15502147584, 512, DiskTransport.Usb), disks[2]);
        Assert.Equal(new Disk("/dev/nvme0n1", null, "Samsung SSD 980 PRO 1TB", "S5GXNF0R123456A", 1000204886016, 512, DiskTransport.Nvme), disks[3]);
        Assert.Equal("Kingston DataTraveler 3.0", disks[2].DisplayName);
    }

    [Fact]
    public void TheStickIsTheDiskWithTheMedium()
    {
        IReadOnlyList<Disk> disks = Sample("lsblk-desktop.json").Disks("/media/elsewhere");

        Assert.Contains(disks, disk => disk.Path == "/dev/sdc");
    }

    [Fact]
    public void LeavesOutReadOnlyEmptyAndVirtualDevices()
    {
        IReadOnlyList<Disk> disks = Sample("lsblk-vm.json").Disks(MediumMount);

        Assert.Equal(["/dev/vda", "/dev/vdc"], disks.Select(disk => disk.Path));
        Assert.Equal(new Disk("/dev/vdc", null, null, "luxos-test-data", 2000398934016, 4096, DiskTransport.Virtio), disks[1]);
        Assert.Equal("/dev/vdc", disks[1].DisplayName);
    }
}
