using LuxOs.Panel.Configuration;
using LuxOs.Panel.HostSystem;
using LuxOs.Panel.Player;
using Microsoft.Extensions.Options;

namespace LuxOs.Panel.Storage;

/// <summary>
/// The maintenance of the storage as systemd timers of the host: a scrub of every archive on the first of the month,
/// where the host has ZFS, a short SMART self-test of every disk on Sundays and an extended one on the fifteenth of the
/// month, at night; a timer missed while the appliance was off runs at the next start. The panel writes the units at its
/// start, replacing what differs
/// </summary>
public sealed class StorageMaintenance : IHostedService
{
    #region Constants

    /// <summary>
    /// Starts a self-test of a kind on every disk smartctl finds, with the device type it finds by opening the disk, since
    /// without opening it a SATA disk passes for SCSI and refuses the test: the kind in <c>$1</c>
    /// </summary>
    private const string SelfTestScript = "smartctl --scan-open | while read -r device flag type rest; do smartctl -d \"$$type\" -t \"$$1\" \"$$device\"; done";

    #endregion

    #region Fields

    /// <summary>
    /// The programs of the host
    /// </summary>
    private readonly HostShell _shell;

    /// <summary>
    /// The service manager of the host
    /// </summary>
    private readonly IUnitManager _units;

    /// <summary>
    /// The settings of the panel
    /// </summary>
    private readonly PanelOptions _options;

    /// <summary>
    /// The machine of the appliance
    /// </summary>
    private readonly HostPlatform _platform;

    /// <summary>
    /// The log of the panel
    /// </summary>
    private readonly ILogger<StorageMaintenance> _log;

    #endregion

    #region Constructor

    /// <summary>
    /// Creates the maintenance
    /// </summary>
    /// <param name="shell">The programs of the host</param>
    /// <param name="units">The service manager of the host</param>
    /// <param name="options">The settings of the panel</param>
    /// <param name="platform">The machine of the appliance</param>
    /// <param name="log">The log of the panel</param>
    public StorageMaintenance(HostShell shell, IUnitManager units, IOptions<PanelOptions> options, HostPlatform platform, ILogger<StorageMaintenance> log)
    {
        this._shell = shell;
        this._units = units;
        this._options = options.Value;
        this._platform = platform;
        this._log = log;
    }

    #endregion

    #region Public methods

    /// <summary>
    /// Writes the units and starts the timers, in the background of the start of the panel
    /// </summary>
    /// <param name="cancellationToken">Cancels the start</param>
    /// <returns>A completed task</returns>
    public Task StartAsync(CancellationToken cancellationToken)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                IReadOnlyList<(string Name, string Text)> units = Units(this._platform.Zfs);
                foreach ((string name, string text) in units)
                    await this._shell.WriteFileAsync(Path.Combine(this._options.SystemdUnitFolder, name), text, "0644", CancellationToken.None);
                await this._units.ReloadAsync();
                foreach (string timer in units.Select(unit => unit.Name).Where(name => name.EndsWith(".timer", StringComparison.Ordinal)))
                {
                    await this._units.EnableAsync(timer);
                    await this._units.RestartAsync(timer);
                }
            }
            catch (Exception error)
            {
                this._log.LogError(error, "The timers of the storage maintenance are not in place");
            }
        }, cancellationToken);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>
    /// The units of the maintenance, by file name
    /// </summary>
    /// <param name="zfs">Whether the host has ZFS, whose archives take a scrub</param>
    /// <returns>The name and the text of each unit</returns>
    internal static IReadOnlyList<(string Name, string Text)> Units(bool zfs) =>
    [
        .. zfs
            ?
            [
                ("lux-scrub.service", Service("Lux OS scrub of the archives", "for pool in $$(zpool list -H -o name); do zpool scrub \"$$pool\"; done", null)),
                ("lux-scrub.timer", Timer("Lux OS monthly scrub of the archives", "*-*-01 03:00")),
            ]
            : Array.Empty<(string, string)>(),
        ("lux-smart-short.service", Service("Lux OS short SMART self-test of the disks", SelfTestScript, "short")),
        ("lux-smart-short.timer", Timer("Lux OS weekly short SMART self-test of the disks", "Sun *-*-* 04:00")),
        ("lux-smart-long.service", Service("Lux OS extended SMART self-test of the disks", SelfTestScript, "long")),
        ("lux-smart-long.timer", Timer("Lux OS monthly extended SMART self-test of the disks", "*-*-15 02:00")),
    ];

    #endregion

    #region Private methods

    /// <summary>
    /// A oneshot service that runs a command of the shell
    /// </summary>
    /// <param name="description">Its description</param>
    /// <param name="script">The command, with <c>$$</c> for a dollar</param>
    /// <param name="argument">The argument of the command in <c>$1</c></param>
    /// <returns>The text of the unit</returns>
    private static string Service(string description, string script, string? argument) => $"""
        [Unit]
        Description={description}

        [Service]
        Type=oneshot
        ExecStart=/bin/sh -c '{script}' sh{(argument is null ? string.Empty : " " + argument)}

        """;

    /// <summary>
    /// A timer that runs its service at a calendar time, or at the next start when the appliance was off
    /// </summary>
    /// <param name="description">Its description</param>
    /// <param name="calendar">When it runs, as <c>OnCalendar=</c> takes it</param>
    /// <returns>The text of the unit</returns>
    private static string Timer(string description, string calendar) => $"""
        [Unit]
        Description={description}

        [Timer]
        OnCalendar={calendar}
        RandomizedDelaySec=30min
        Persistent=true

        [Install]
        WantedBy=timers.target

        """;

    #endregion
}
