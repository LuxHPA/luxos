using LuxHPA.Api.Client;

namespace LuxOs.Panel.Configuration;

/// <summary>
/// The settings of the panel, from the <c>Panel</c> section of the configuration. The panel sees the host paths at the
/// same place as the host, so a path it writes is the path it hands to the containers it creates
/// </summary>
public sealed class PanelOptions
{
    #region Constants

    /// <summary>
    /// The section of the configuration that holds the settings
    /// </summary>
    public const string Section = "Panel";

    #endregion

    #region Properties

#if DEBUG
    /// <summary>
    /// Whether the sample host of a development run is a Raspberry Pi rather than a PC
    /// </summary>
    public bool SampleRaspberryPi { get; set; }
#endif

    /// <summary>
    /// The folder of the persistent data: one folder per service, the native player included
    /// </summary>
    public string DataRoot { get; set; } = "/var/lib/lux";

    /// <summary>
    /// The folder of the music, mounted in the media servers
    /// </summary>
    public string MusicPath { get; set; } = "/srv/music";

    /// <summary>
    /// The address of the Docker Engine API
    /// </summary>
    public string DockerEndpoint { get; set; } = "unix:///var/run/docker.sock";

    /// <summary>
    /// The name of the container the panel runs in
    /// </summary>
    public string PanelContainer { get; set; } = "luxos-panel";

    /// <summary>
    /// The image repository of the panel
    /// </summary>
    public string PanelImage { get; set; } = "ghcr.io/luxhpa/luxos-panel";

    /// <summary>
    /// The systemd unit of LuxPlayer
    /// </summary>
    public string LuxPlayerUnit { get; set; } = "luxplayer.service";

    /// <summary>
    /// The time zone handed to the media servers, by its IANA name
    /// </summary>
    public string TimeZone { get; set; } = TimeZoneInfo.Local.Id;

    /// <summary>
    /// The folder of the host where the panel writes the systemd units of the music mounts
    /// </summary>
    public string SystemdUnitFolder { get; set; } = "/etc/systemd/system";

    /// <summary>
    /// The folder where the host shows the music to Samba, with only its sources writable
    /// </summary>
    public string MusicSharePath { get; set; } = "/run/lux/share";

    /// <summary>
    /// The folder of the hardware monitors of the host
    /// </summary>
    public string HardwareMonitors { get; set; } = "/sys/class/hwmon";

    /// <summary>
    /// The folder of the devices of the graphics drivers of the host
    /// </summary>
    public string GraphicsDevices { get; set; } = "/sys/class/drm";

    /// <summary>
    /// The configuration file of Samba on the host
    /// </summary>
    public string SambaConfig { get; set; } = "/etc/samba/smb.conf";

    /// <summary>
    /// The port of LuxDSP on the host
    /// </summary>
    public int LuxDspPort { get; set; } = LuxDspAddress.DefaultPort;

    /// <summary>
    /// The port of LuxController on the host
    /// </summary>
    public int LuxControllerPort { get; set; } = 8791;

    /// <summary>
    /// The seconds between two readings of the statistics
    /// </summary>
    public int StatsIntervalSeconds { get; set; } = 1;

    #endregion
}
