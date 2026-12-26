using LuxHPA.Api;
using LuxOs.Panel.Backup;
using LuxOs.Panel.Catalog;
using LuxOs.Panel.Sound;
using LuxOs.Panel.Storage;

namespace LuxOs.Panel.Setup;

/// <summary>
/// What the person answered in the first setup so far
/// </summary>
public sealed class SetupAnswers
{
    #region Properties

    /// <summary>
    /// The name typed for the appliance
    /// </summary>
    public string? Name { get; set; }

    /// <summary>
    /// The host name given to the appliance
    /// </summary>
    public string? HostName { get; set; }

    /// <summary>
    /// Whether the configuration comes from a backup rather than new answers
    /// </summary>
    public bool Restore { get; set; }

    /// <summary>
    /// The backup the configuration was restored from, once restored
    /// </summary>
    public BackupManifest? Restored { get; set; }

    /// <summary>
    /// The sources of music of the restored configuration this host has, put back in place at the end
    /// </summary>
    public IReadOnlyList<MusicLocation> RestoredMusic { get; set; } = [];

    /// <summary>
    /// Whether a source of music of the restored configuration is missing on this host, which asks for the music of the
    /// media server again
    /// </summary>
    public bool MusicMissing { get; set; }

    /// <summary>
    /// The services of the restored configuration this appliance cannot run
    /// </summary>
    public IReadOnlyList<ServiceId> UnavailableServices { get; set; } = [];

    /// <summary>
    /// The services to install, in the order they are installed: LuxDSP first, so that LuxController and the media
    /// server find it
    /// </summary>
    public SortedSet<ServiceId> Services { get; } = [];

    /// <summary>
    /// Where the music comes from
    /// </summary>
    public MusicSource MusicSource { get; set; } = MusicSource.Local;

    /// <summary>
    /// Whether the local disks are used as they are rather than formatted into a new archive
    /// </summary>
    public bool KeepDisks { get; set; } = true;

    /// <summary>
    /// Whether the music folder of the system disk holds music, among the sources used as they are
    /// </summary>
    public bool SystemDiskMusic { get; set; }

    /// <summary>
    /// The filesystems used as they are: the name each shows, by identifier
    /// </summary>
    public Dictionary<string, string> Volumes { get; } = [];

    /// <summary>
    /// The archives found on the disks, used as they are, by name
    /// </summary>
    public HashSet<string> Archives { get; } = [];

    /// <summary>
    /// The disks of the new archive, by identity
    /// </summary>
    public HashSet<string> ArchiveDisks { get; } = [];

    /// <summary>
    /// The name of the new archive
    /// </summary>
    public string ArchiveName { get; set; } = "music";

    /// <summary>
    /// How the new archive spreads the music over its disks
    /// </summary>
    public ArchiveMode? ArchiveMode { get; set; }

    /// <summary>
    /// The protocol of the network share
    /// </summary>
    public ShareProtocol ShareProtocol { get; set; } = ShareProtocol.Smb;

    /// <summary>
    /// The server of the network share
    /// </summary>
    public string? ShareServer { get; set; }

    /// <summary>
    /// The share or exported path
    /// </summary>
    public string? SharePath { get; set; }

    /// <summary>
    /// The user of the SMB share, none for a guest share
    /// </summary>
    public string? ShareUser { get; set; }

    /// <summary>
    /// The password of the SMB share
    /// </summary>
    public string? SharePassword { get; set; }

    /// <summary>
    /// The outcome of the last test of the network share, for the share it tested
    /// </summary>
    public (NetworkShare Share, ShareTest Test)? ShareTest { get; set; }

    /// <summary>
    /// Whether the local music is shared on the home network
    /// </summary>
    public bool ExportMusic { get; set; }

    /// <summary>
    /// The user of the share of the local music
    /// </summary>
    public string? ExportUser { get; set; }

    /// <summary>
    /// The password of the share of the local music
    /// </summary>
    public string? ExportPassword { get; set; }

    /// <summary>
    /// The media server among the services, or <see langword="null"/> without one
    /// </summary>
    public ServiceId? MediaServer => this.Services.Contains(ServiceId.Lms) ? ServiceId.Lms : this.Services.Contains(ServiceId.Roon) ? ServiceId.Roon : null;

    /// <summary>
    /// The PCI address of the graphics card given to LuxDSP, none for the processor
    /// </summary>
    public string? GraphicsSlot { get; set; }

    /// <summary>
    /// The outcome of the Vulkan check of LuxDSP, for the card it checked
    /// </summary>
    public (string? Slot, VulkanReport Report)? GraphicsCheck { get; set; }

    /// <summary>
    /// The sound output chosen, <see langword="null"/> until it is
    /// </summary>
    public SoundChoice? SoundCard { get; set; }

    /// <summary>
    /// The sound output in use when the setup first read it, which the host restarts to leave
    /// </summary>
    public SoundChoice? SoundCardAtStart { get; set; }

    /// <summary>
    /// The network share as answered
    /// </summary>
    public NetworkShare Share => new NetworkShare(
        this.ShareProtocol,
        this.ShareServer?.Trim() ?? string.Empty,
        this.SharePath?.Trim() ?? string.Empty,
        this.ShareProtocol == ShareProtocol.Smb && !string.IsNullOrWhiteSpace(this.ShareUser) ? new ShareCredentials(this.ShareUser.Trim(), this.SharePassword ?? string.Empty) : null);

    #endregion
}

/// <summary>
/// Where the music comes from
/// </summary>
public enum MusicSource
{
    /// <summary>
    /// Disks of the appliance
    /// </summary>
    Local,

    /// <summary>
    /// A share on the network
    /// </summary>
    Network,
}
