using LuxOs.Panel.Storage;

namespace LuxOs.Panel.Tests;

/// <summary>
/// The reading of the archives and of the health of the disks, the progress of a rebuild, the disks that can replace or
/// join a disk of an archive, and the timers of the maintenance
/// </summary>
public sealed class StorageTests
{
    #region Constants

    /// <summary>
    /// <c>zpool status -j --json-int -p</c> of a healthy mirror whose last scrub found two errors
    /// </summary>
    private const string HealthyMirror = """
        {
          "output_version": {"command": "zpool status", "vers_major": 0, "vers_minor": 1},
          "pools": {
            "vault": {
              "name": "vault", "state": "ONLINE", "pool_guid": 1203982384756123, "txg": 81233, "spa_version": 5000, "zpl_version": 5,
              "status": "", "action": "", "error_count": 0,
              "scan_stats": {
                "function": "SCRUB", "state": "FINISHED", "start_time": 1764554400, "end_time": 1764565200,
                "to_examine": 1240000000000, "examined": 1240000000000, "skipped": 0, "processed": 0, "errors": 2,
                "bytes_per_scan": 0, "pass_start": 1764554400, "scrub_pause": 0, "scrub_spent_paused": 0,
                "issued_bytes_per_scan": 1240000000000, "issued": 1240000000000
              },
              "vdevs": {
                "vault": {
                  "name": "vault", "vdev_type": "root", "guid": 1203982384756123, "class": "normal", "state": "ONLINE",
                  "alloc_space": 1240000000000, "total_space": 1990000000000, "def_space": 1990000000000,
                  "read_errors": 0, "write_errors": 0, "checksum_errors": 0,
                  "vdevs": {
                    "mirror-0": {
                      "name": "mirror-0", "vdev_type": "mirror", "guid": 4711, "class": "normal", "state": "ONLINE",
                      "alloc_space": 1240000000000, "total_space": 1990000000000, "def_space": 1990000000000,
                      "read_errors": 0, "write_errors": 0, "checksum_errors": 0,
                      "vdevs": {
                        "ata-ST2000VN004-2E4164_Z52A1-part1": {
                          "name": "ata-ST2000VN004-2E4164_Z52A1-part1", "vdev_type": "disk", "guid": 5011,
                          "path": "/dev/disk/by-id/ata-ST2000VN004-2E4164_Z52A1-part1", "class": "normal", "state": "ONLINE",
                          "rep_dev_size": 2000388096000, "phys_space": 2000398934016,
                          "read_errors": 0, "write_errors": 0, "checksum_errors": 1
                        },
                        "ata-ST2000VN004-2E4164_Z52A2-part1": {
                          "name": "ata-ST2000VN004-2E4164_Z52A2-part1", "vdev_type": "disk", "guid": 5012,
                          "path": "/dev/disk/by-id/ata-ST2000VN004-2E4164_Z52A2-part1", "class": "normal", "state": "ONLINE",
                          "rep_dev_size": 2000388096000, "phys_space": 2000398934016,
                          "read_errors": 0, "write_errors": 0, "checksum_errors": 1
                        }
                      }
                    }
                  }
                }
              }
            }
          }
        }
        """;

    /// <summary>
    /// A RAIDZ1 archive that lost a disk, which a new disk replaces while the rebuild runs, with a cache device
    /// </summary>
    private const string Resilvering = """
        {
          "output_version": {"command": "zpool status", "vers_major": 0, "vers_minor": 1},
          "pools": {
            "music": {
              "name": "music", "state": "DEGRADED", "pool_guid": "9001", "error_count": "0",
              "status": "One or more devices is currently being resilvered.",
              "scan_stats": {
                "function": "RESILVER", "state": "SCANNING", "start_time": "1764554400", "end_time": "0",
                "to_examine": "3400000000000", "examined": "1700000000000", "skipped": "400000000000", "processed": "500000000000", "errors": "0",
                "bytes_per_scan": "0", "pass_start": "1764554400", "scrub_pause": "0", "scrub_spent_paused": "0",
                "issued_bytes_per_scan": "1500000000000", "issued": "1500000000000"
              },
              "vdevs": {
                "music": {
                  "name": "music", "vdev_type": "root", "guid": "9001", "class": "normal", "state": "DEGRADED",
                  "alloc_space": "6900000000000", "total_space": "11900000000000",
                  "vdevs": {
                    "raidz1-0": {
                      "name": "raidz1-0", "vdev_type": "raidz", "guid": "8001", "class": "normal", "state": "DEGRADED",
                      "vdevs": {
                        "ata-WDC_WD40EFPX-68C6CN0_WD-WX61-part1": {
                          "name": "ata-WDC_WD40EFPX-68C6CN0_WD-WX61-part1", "vdev_type": "disk", "guid": "4021",
                          "path": "/dev/disk/by-id/ata-WDC_WD40EFPX-68C6CN0_WD-WX61-part1", "state": "ONLINE",
                          "rep_dev_size": "4000776716288", "read_errors": "0", "write_errors": "0", "checksum_errors": "0"
                        },
                        "replacing-1": {
                          "name": "replacing-1", "vdev_type": "replacing", "guid": "7001", "state": "DEGRADED",
                          "vdevs": {
                            "1734908234098234098": {
                              "name": "1734908234098234098", "vdev_type": "disk", "guid": "1734908234098234098",
                              "was": "/dev/disk/by-id/ata-WDC_WD40EFPX-68C6CN0_WD-WX63-part1", "state": "UNAVAIL",
                              "not_present": "1", "read_errors": "0", "write_errors": "0", "checksum_errors": "0"
                            },
                            "ata-WDC_WD40EFPX-68C6CN0_WD-WX64-part1": {
                              "name": "ata-WDC_WD40EFPX-68C6CN0_WD-WX64-part1", "vdev_type": "disk", "guid": "4024",
                              "path": "/dev/disk/by-id/ata-WDC_WD40EFPX-68C6CN0_WD-WX64-part1", "state": "ONLINE",
                              "rep_dev_size": "4000776716288", "read_errors": "0", "write_errors": "0", "checksum_errors": "0"
                            }
                          }
                        },
                        "ata-WDC_WD40EFPX-68C6CN0_WD-WX62-part1": {
                          "name": "ata-WDC_WD40EFPX-68C6CN0_WD-WX62-part1", "vdev_type": "disk", "guid": "4022",
                          "path": "/dev/disk/by-id/ata-WDC_WD40EFPX-68C6CN0_WD-WX62-part1", "state": "ONLINE",
                          "rep_dev_size": "4000776716288", "read_errors": "3", "write_errors": "0", "checksum_errors": "0"
                        }
                      }
                    }
                  }
                },
                "nvme-cache": {
                  "name": "nvme-cache", "vdev_type": "disk", "guid": "6001", "class": "l2cache", "state": "ONLINE"
                }
              }
            }
          }
        }
        """;

    /// <summary>
    /// <c>smartctl -j -a</c> of a SATA hard disk with reallocated sectors and a short self-test that passed
    /// </summary>
    private const string SataHardDisk = """
        {
          "json_format_version": [1, 0],
          "smartctl": {"version": [7, 4], "exit_status": 0},
          "device": {"name": "/dev/sda", "type": "sat", "protocol": "ATA"},
          "model_name": "WDC WD40EFPX-68C6CN0", "serial_number": "WD-WX61",
          "rotation_rate": 5400,
          "smart_status": {"passed": true},
          "ata_smart_attributes": {"revision": 16, "table": [
            {"id": 1, "name": "Raw_Read_Error_Rate", "value": 200, "worst": 200, "thresh": 51, "raw": {"value": 0, "string": "0"}},
            {"id": 5, "name": "Reallocated_Sector_Ct", "value": 199, "worst": 199, "thresh": 140, "raw": {"value": 8, "string": "8"}},
            {"id": 194, "name": "Temperature_Celsius", "value": 109, "worst": 98, "thresh": 0, "raw": {"value": 41, "string": "41"}}
          ]},
          "power_on_time": {"hours": 18400},
          "temperature": {"current": 41},
          "ata_smart_self_test_log": {"standard": {"revision": 1, "table": [
            {"type": {"value": 1, "string": "Short offline"}, "status": {"value": 0, "string": "Completed without error", "passed": true}, "lifetime_hours": 18390},
            {"type": {"value": 2, "string": "Extended offline"}, "status": {"value": 0, "string": "Completed without error", "passed": true}, "lifetime_hours": 18000}
          ], "count": 2, "error_count_total": 0, "error_count_outdated": 0}}
        }
        """;

    /// <summary>
    /// A SATA SSD whose device statistics give its wear, with a failed self-test
    /// </summary>
    private const string SataSolidState = """
        {
          "smartctl": {"exit_status": 4},
          "rotation_rate": 0,
          "smart_status": {"passed": true},
          "ata_smart_attributes": {"table": [
            {"id": 5, "name": "Reallocated_Sector_Ct", "value": 100, "raw": {"value": 0, "string": "0"}},
            {"id": 177, "name": "Wear_Leveling_Count", "value": 91, "raw": {"value": 54, "string": "54"}}
          ]},
          "ata_device_statistics": {"pages": [
            {"number": 1, "name": "General Statistics", "table": [{"offset": 8, "name": "Power-on Hours", "value": 9000}]},
            {"number": 7, "name": "Solid State Device Statistics", "table": [{"offset": 8, "name": "Percentage Used Endurance Indicator", "value": 7}]}
          ]},
          "temperature": {"current": 38, "op_limit_max": 70},
          "power_on_time": {"hours": 9000},
          "ata_smart_self_test_log": {"standard": {"table": [
            {"type": {"value": 1, "string": "Short offline"}, "status": {"value": 121, "string": "Completed: read failure", "passed": false}, "lifetime_hours": 8990}
          ]}}
        }
        """;

    /// <summary>
    /// An NVMe SSD with its wear, its warning temperature and a short self-test
    /// </summary>
    private const string Nvme = """
        {
          "smartctl": {"exit_status": 0},
          "device": {"name": "/dev/nvme0", "type": "nvme", "protocol": "NVMe"},
          "smart_status": {"passed": true, "nvme": {"value": 0}},
          "nvme_smart_health_information_log": {"critical_warning": 0, "temperature": 44, "available_spare": 100, "percentage_used": 3, "power_on_hours": 6120},
          "nvme_composite_temperature_threshold": {"warning": 82, "critical": 85},
          "temperature": {"current": 44},
          "power_on_time": {"hours": 6120},
          "nvme_self_test_log": {"current_self_test_operation": {"value": 0}, "table": [
            {"self_test_code": {"value": 1, "string": "Short"}, "self_test_result": {"value": 0, "string": "Completed without error"}, "power_on_hours": 6100}
          ]}
        }
        """;

    /// <summary>
    /// A hard disk asleep, which <c>-n standby</c> did not wake
    /// </summary>
    private const string Asleep = """
        {
          "smartctl": {"exit_status": 2, "messages": [{"string": "Device is in STANDBY mode, exit(2)", "severity": "information"}]},
          "device": {"name": "/dev/sdb", "type": "sat", "protocol": "ATA"}
        }
        """;

    #endregion

    #region Public methods

    /// <summary>
    /// The address of a share reads with either slash for SMB and as server and path for NFS; an address of the other
    /// protocol or without a share reads as none
    /// </summary>
    [Fact]
    public void ShareAddressesParse()
    {
        ShareCredentials user = new ShareCredentials("music", "secret");

        Assert.Equal(new NetworkShare(ShareProtocol.Smb, "nas", "musica/flac", user), NetworkShare.Parse(ShareProtocol.Smb, @" \\nas\musica\flac\ ", user));
        Assert.Equal("//nas/musica", NetworkShare.Parse(ShareProtocol.Smb, "//nas/musica", null)!.Address);
        Assert.Equal("nas:/export/music", NetworkShare.Parse(ShareProtocol.Nfs, "nas:/export/music", user)!.Address);
        Assert.Null(NetworkShare.Parse(ShareProtocol.Nfs, "nas:/export/music", user)!.Credentials);
        Assert.Null(NetworkShare.Parse(ShareProtocol.Smb, "nas:/export/music", null));
        Assert.Null(NetworkShare.Parse(ShareProtocol.Smb, "//nas/", null));
        Assert.Null(NetworkShare.Parse(ShareProtocol.Nfs, "//nas/musica", null));
    }

    /// <summary>
    /// A healthy mirror reads as a protected mirror of two disks, with its space and the errors of its last scrub
    /// </summary>
    [Fact]
    public void HealthyMirrorReads()
    {
        Archive archive = Assert.Single(ZpoolStatus.Parse(HealthyMirror));

        Assert.Equal("vault", archive.Name);
        Assert.Equal("1203982384756123", archive.Guid);
        Assert.Same(ArchiveMode.Mirror, archive.Mode);
        Assert.True(archive.Protected);
        Assert.Equal(2, archive.Members.Count());
        Assert.Equal(2000388096000, archive.Members.First().SizeBytes);
        Assert.Equal("ata-ST2000VN004-2E4164_Z52A1", archive.Members.First().DiskId);
        Assert.Equal(1, archive.Members.First().Errors);
        Assert.Equal(1990000000000, archive.TotalBytes);
        Assert.Equal(2, archive.Scan!.Errors);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1764565200), archive.Scan.End);
    }

    /// <summary>
    /// A rebuild reads as a RAIDZ1 group of four entries, the gone and the new disk replacing, the cache left out; its
    /// progress counts the bytes issued of those to examine but the skipped
    /// </summary>
    [Fact]
    public void ResilverReadsWithItsProgress()
    {
        Archive archive = Assert.Single(ZpoolStatus.Parse(Resilvering));
        ArchiveGroup group = Assert.Single(archive.Groups);

        Assert.Same(ArchiveMode.RaidZ1, archive.Mode);
        Assert.True(archive.Resilvering);
        Assert.False(archive.Protected);
        Assert.Equal(4, group.Members.Count);
        ArchiveMember gone = group.Members.Single(member => member.State == "UNAVAIL");
        Assert.True(gone.Replacing);
        Assert.Equal("ata-WDC_WD40EFPX-68C6CN0_WD-WX63", gone.DiskId);
        Assert.Null(gone.SizeBytes);
        Assert.True(group.Members.Single(member => member.Guid == "4024").Replacing);
        Assert.False(group.Members.Single(member => member.Guid == "4022").Replacing);

        // 1.5 TB of 3 TB issued in an hour: half done, an hour left
        ScanProgress progress = archive.Scan!.Progress(DateTimeOffset.FromUnixTimeSeconds(1764554400 + 3600));
        Assert.Equal(50, progress.Percent, 3);
        Assert.Equal(TimeSpan.FromHours(1), progress.Left);
    }

    /// <summary>
    /// A rebuild too slow to tell gives no time left, as zpool does under 10 MiB/s
    /// </summary>
    [Fact]
    public void SlowRebuildHasNoEstimate()
    {
        DateTimeOffset start = DateTimeOffset.FromUnixTimeSeconds(1764554400);
        ArchiveScan scan = new ArchiveScan(ArchiveScan.Resilver, ArchiveScan.Scanning, start, null, 1_000_000_000_000, 0, 1_000_000, 0, 0, start, 1_000_000, 0);

        Assert.Null(scan.Progress(start.AddSeconds(10)).Left);
    }

    /// <summary>
    /// The expansion of a RAIDZ group tells its share reflowed and the time left at the pace so far
    /// </summary>
    [Fact]
    public void ExpansionProgress()
    {
        DateTimeOffset start = DateTimeOffset.FromUnixTimeSeconds(1764554400);
        ArchiveExpansion expansion = new ArchiveExpansion(ArchiveScan.Scanning, start, 4_000_000_000_000, 1_000_000_000_000);

        ScanProgress progress = expansion.Progress(start.AddHours(2));

        Assert.Equal(25, progress.Percent, 3);
        Assert.Equal(TimeSpan.FromHours(6), progress.Left);
    }

    /// <summary>
    /// The health of a SATA hard disk: passed, its temperature with the limit of hard disks, its reallocated sectors, no
    /// wear, its last self-test
    /// </summary>
    [Fact]
    public void SataHardDiskHealth()
    {
        DiskHealth health = SmartReport.Parse(SataHardDisk);

        Assert.True(health.Passed);
        Assert.False(health.Solid);
        Assert.Equal(41, health.TemperatureCelsius);
        Assert.Equal(SmartReport.HardDiskLimit, health.TemperatureLimit);
        Assert.Equal(8, health.ReallocatedSectors);
        Assert.Null(health.WearPercent);
        Assert.Equal(18400, health.PowerOnHours);
        Assert.Equal(new SelfTest("Short offline", true, "Completed without error", 18390), health.LastTest);
        Assert.False(health.Failing);
        Assert.False(health.Hot);
    }

    /// <summary>
    /// A SATA SSD takes its wear from the endurance indicator before the attributes, and a failed self-test makes it
    /// failing even though its overall status passed
    /// </summary>
    [Fact]
    public void SataSolidStateHealth()
    {
        DiskHealth health = SmartReport.Parse(SataSolidState);

        Assert.True(health.Solid);
        Assert.Equal(7, health.WearPercent);
        Assert.Equal(70, health.TemperatureLimit);
        Assert.Equal(0, health.ReallocatedSectors);
        Assert.True(health.Failing);
    }

    /// <summary>
    /// An NVMe SSD takes its wear from its health log and its limit from its warning temperature
    /// </summary>
    [Fact]
    public void NvmeHealth()
    {
        DiskHealth health = SmartReport.Parse(Nvme);

        Assert.True(health.Solid);
        Assert.Equal(3, health.WearPercent);
        Assert.Equal(82, health.TemperatureLimit);
        Assert.Null(health.ReallocatedSectors);
        Assert.Equal(new SelfTest("Short", true, "Completed without error", 6100), health.LastTest);
    }

    /// <summary>
    /// A disk asleep has no data and is neither failing nor hot
    /// </summary>
    [Fact]
    public void AsleepDiskStaysAsleep()
    {
        DiskHealth health = SmartReport.Parse(Asleep);

        Assert.True(health.Asleep);
        Assert.Null(health.Passed);
        Assert.False(health.Failing);
        Assert.False(health.Hot);
    }

    /// <summary>
    /// A disk replacing a gone one is free, not of the system, not a source of music nor the disk of the backups, and at
    /// least as large as the disks of its group; the smallest fitting disk comes first
    /// </summary>
    [Fact]
    public void ReplacementsFitTheGroup()
    {
        Archive archive = Assert.Single(ZpoolStatus.Parse(Resilvering)) with { Scan = null };
        ArchiveMember gone = archive.Members.Single(member => member.State == "UNAVAIL") with { Replacing = false };
        archive = archive with { Groups = [archive.Groups[0] with { Members = [.. archive.Groups[0].Members.Where(member => member.Guid != "4024" && member.Guid != gone.Guid), gone] }] };
        Disk member = new Disk("/dev/sde", "/dev/disk/by-id/ata-WDC_WD40EFPX-68C6CN0_WD-WX61", "WD40EFPX", "WD-WX61", 4_000_787_030_016, "sata", []);
        Disk small = new Disk("/dev/sdf", "/dev/disk/by-id/ata-small", "Small", "S1", 2_000_398_934_016, "sata", []);
        Disk large = new Disk("/dev/sdg", "/dev/disk/by-id/ata-large", "Large", "L1", 8_001_563_222_016, "sata", []);
        Disk fitting = new Disk("/dev/sdh", "/dev/disk/by-id/ata-fitting", "Fitting", "F1", 4_000_787_030_016, "sata", []);
        Disk music = new Disk("/dev/sdi", "/dev/disk/by-id/ata-music", "Music", "M1", 8_001_563_222_016, "sata", [new Volume("/dev/sdi1", "ext4", "Music", "uuid-music", 8_001_563_222_016)]);
        Disk backups = new Disk("/dev/sdj", "/dev/disk/by-id/usb-backups", "Backups", "B1", 8_001_563_222_016, "usb", [new Volume("/dev/sdj1", "exfat", "Backups", "uuid-backups", 8_001_563_222_016)]);
        Disk system = new Disk("/dev/nvme0n1", "/dev/disk/by-id/nvme-system", "System", "N1", 8_001_563_222_016, "nvme", [], true);
        List<MusicLocation> sources = [new MusicLocation(MusicLocationKind.Volume, "uuid-music", "/srv/music/Music", "Music")];

        Assert.True(DiskChoice.Replaceable(archive, gone));
        IReadOnlyList<Disk> choices = DiskChoice.Replacements(archive, gone, [member, small, large, fitting, music, backups, system], [archive], sources, "uuid-backups");

        Assert.Equal([fitting, large], choices);
    }

    /// <summary>
    /// The disks taken for an archive are found after the kernel names them in another order, and a
    /// disk that is gone stops the creation
    /// </summary>
    [Fact]
    public void TakenDisksAreTheOnesChosen()
    {
        Disk first = new Disk("/dev/sdb", "/dev/disk/by-id/ata-first", "First", "F1", 4_000_787_030_016, "sata", []);
        Disk second = new Disk("/dev/sda", "/dev/disk/by-id/ata-second", "Second", "S1", 4_000_787_030_016, "sata", []);

        Assert.Equal([first], DiskChoice.Taken([second, first], [first.Identity]));
        Assert.Throws<InvalidOperationException>(() => DiskChoice.Taken([second], [first.Identity, second.Identity]));
    }

    /// <summary>
    /// A disk of an archive cannot be replaced while the archive rebuilds, when it works, or in a single-disk archive;
    /// a disk is added only to a protected mirror or RAIDZ group that is not already growing
    /// </summary>
    [Fact]
    public void ReplaceAndAddOnlyWhenTheyApply()
    {
        Archive resilvering = Assert.Single(ZpoolStatus.Parse(Resilvering));
        Archive mirror = Assert.Single(ZpoolStatus.Parse(HealthyMirror));
        ArchiveMember offline = mirror.Members.First() with { State = "OFFLINE" };
        Archive single = new Archive("one", "1", "ONLINE", [new ArchiveGroup("disk", "disk", "FAULTED", [offline])], null, null, 0, 0, 0);

        Assert.False(DiskChoice.Replaceable(resilvering, resilvering.Members.Single(member => member.State == "UNAVAIL")));
        Assert.False(DiskChoice.Replaceable(mirror, mirror.Members.First()));
        Assert.False(DiskChoice.Replaceable(single, offline));
        Assert.True(DiskChoice.Expandable(mirror, mirror.Groups[0]));
        Assert.False(DiskChoice.Expandable(resilvering, resilvering.Groups[0]));
        Assert.False(DiskChoice.Expandable(mirror with { Expansion = new ArchiveExpansion(ArchiveScan.Scanning, null, 1, 0) }, mirror.Groups[0]));
    }

    /// <summary>
    /// The names of the archives to import come from the listing of <c>zpool import</c>, without those that cannot open
    /// </summary>
    [Fact]
    public void ImportListingNamesThePools()
    {
        const string listing = """
               pool: music
                 id: 9001
              state: ONLINE
             action: The pool can be imported using its name or numeric identifier.
             config:

                    music                                       ONLINE
                      raidz1-0                                  ONLINE
                        ata-WDC_WD40EFPX-68C6CN0_WD-WX61-part1  ONLINE

               pool: vault
                 id: 9002
              state: DEGRADED
             status: One or more devices are missing from the system.
             config:

                    vault                                       DEGRADED
                      mirror-0                                  DEGRADED
                        ata-WDC_WD40EFPX-68C6CN0_WD-WX62-part1  ONLINE
                        9003                                    UNAVAIL

               pool: lost
                 id: 9004
              state: UNAVAIL
             status: One or more devices are missing from the system.
             action: The pool cannot be imported. Attach the missing devices and try again.
            """;

        Assert.Equal(["music", "vault"], ZfsArchiveHost.ImportListing(listing));
        Assert.Empty(ZfsArchiveHost.ImportListing("no pools available to import"));
    }

    /// <summary>
    /// The maintenance runs a monthly scrub and two SMART tests from timers that catch up after the appliance was off
    /// </summary>
    [Fact]
    public void MaintenanceTimers()
    {
        Dictionary<string, string> units = StorageMaintenance.Units(true).ToDictionary(unit => unit.Name, unit => unit.Text);

        Assert.Contains("OnCalendar=*-*-01 03:00", units["lux-scrub.timer"]);
        Assert.All(units.Where(unit => unit.Key.EndsWith(".timer", StringComparison.Ordinal)), unit => Assert.Contains("Persistent=true", unit.Value));
        Assert.All(units.Where(unit => unit.Key.EndsWith(".timer", StringComparison.Ordinal)), unit => Assert.True(units.ContainsKey(unit.Key.Replace(".timer", ".service", StringComparison.Ordinal))));
    }

    /// <summary>
    /// A host without ZFS keeps the SMART tests and goes without the scrub
    /// </summary>
    [Fact]
    public void MaintenanceWithoutZfs()
    {
        Assert.Equal(
            ["lux-smart-short.service", "lux-smart-short.timer", "lux-smart-long.service", "lux-smart-long.timer"],
            StorageMaintenance.Units(false).Select(unit => unit.Name));
    }

    /// <summary>
    /// ZFS takes a name that starts with a letter, and none of the names it keeps for itself
    /// </summary>
    [Theory]
    [InlineData("music", true)]
    [InlineData("Music_2.a-b", true)]
    [InlineData("2music", false)]
    [InlineData("raidz1", false)]
    [InlineData("Mirror", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void ArchiveNames(string? name, bool valid)
    {
        Assert.Equal(valid, ArchiveMode.ValidName(name));
    }

    #endregion
}
