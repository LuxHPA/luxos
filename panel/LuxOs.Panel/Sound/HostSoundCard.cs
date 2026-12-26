using LuxOs.Panel.HostSystem;

namespace LuxOs.Panel.Sound;

/// <summary>
/// The sound card of the host through <c>lux-sound-card</c>, which keeps the lines across the updates of the system
/// </summary>
/// <param name="shell">The programs of the host</param>
public sealed class HostSoundCard(HostShell shell) : ISoundCardHost
{
    #region Constants

    /// <summary>
    /// The command of the host
    /// </summary>
    internal const string Command = "/usr/lib/lux/lux-sound-card";

    /// <summary>
    /// The device tree the firmware hands over
    /// </summary>
    private const string DeviceTree = "/proc/device-tree";

    #endregion

    #region Public methods

    /// <inheritdoc />
    public SoundBoard Board() => SoundBoard.Read(DeviceTree);

    /// <inheritdoc />
    public Task<string> LinesAsync(CancellationToken cancellation) => shell.RunAsync(Command, ["get"], null, cancellation);

    /// <inheritdoc />
    public Task SetLinesAsync(string lines, CancellationToken cancellation) =>
        shell.RunAsync(Command, ["set"], lines.Length == 0 ? lines : lines + "\n", cancellation);

    #endregion
}
