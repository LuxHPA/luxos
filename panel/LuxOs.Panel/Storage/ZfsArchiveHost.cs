using System.Globalization;
using System.Text.RegularExpressions;
using LuxOs.Panel.Configuration;
using LuxOs.Panel.HostSystem;
using Microsoft.Extensions.Options;

namespace LuxOs.Panel.Storage;

/// <summary>
/// The ZFS archives of the host through the ZFS tools of the host, and the SMART data of its disks through smartctl; a host
/// without ZFS has no archives
/// </summary>
/// <param name="shell">The programs of the host</param>
/// <param name="options">The settings of the panel</param>
/// <param name="platform">The machine of the appliance</param>
public sealed partial class ZfsArchiveHost(HostShell shell, IOptions<PanelOptions> options, HostPlatform platform) : IArchiveHost, IDiskHealthReader
{
    #region Public methods

    /// <inheritdoc />
    public async Task<IReadOnlyList<Archive>> ArchivesAsync(CancellationToken cancellation) =>
        platform.Zfs ? ZpoolStatus.Parse(await shell.RunAsync("zpool", ZpoolStatus.Arguments, null, cancellation)) : [];

    /// <inheritdoc />
    public async Task<(long Used, long Available)> SpaceAsync(string name, CancellationToken cancellation)
    {
        string[] values = (await shell.RunAsync("zfs", ["get", "-H", "-p", "-o", "value", "used,available", name], null, cancellation))
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return (long.Parse(values[0], CultureInfo.InvariantCulture), long.Parse(values[1], CultureInfo.InvariantCulture));
    }

    /// <inheritdoc />
    public Task ReplaceAsync(string name, string member, string disk, CancellationToken cancellation) =>
        shell.RunAsync("zpool", ["replace", "-f", name, member, disk], null, cancellation);

    /// <inheritdoc />
    public Task ScrubAsync(string name, CancellationToken cancellation) =>
        shell.RunAsync("zpool", ["scrub", name], null, cancellation);

    /// <inheritdoc />
    public Task AttachAsync(string name, string target, string disk, CancellationToken cancellation) =>
        shell.RunAsync("zpool", ["attach", "-f", name, target, disk], null, cancellation);

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> ImportableAsync(CancellationToken cancellation)
    {
        if (!platform.Zfs)
            return [];

        try
        {
            return ImportListing(await shell.RunAsync("zpool", ["import", "-d", "/dev/disk/by-id"], null, cancellation));
        }
        catch (HostCommandException)
        {
            // zpool ends with an error when it finds no archive to import
            return [];
        }
    }

    /// <inheritdoc />
    public Task ImportAsync(string name, CancellationToken cancellation) =>
        shell.RunAsync("sh", ["-c", "zpool import -d /dev/disk/by-id -N \"$1\" && zfs set mountpoint=\"$2\" \"$1\" && zfs mount -a", "sh", name, Path.Combine(options.Value.MusicPath, name)], null, cancellation);

    /// <inheritdoc />
    /// <remarks>The empty folder the archive was mounted on goes too, or it would stay among the music as an empty one</remarks>
    public Task ExportAsync(string name, CancellationToken cancellation) =>
        shell.RunAsync("sh", ["-c", "folder=$(zfs get -H -o value mountpoint \"$1\") && zpool export \"$1\" && { rmdir \"$folder\" 2>/dev/null || true; }", "sh", name], null, cancellation);

    /// <inheritdoc />
    public async Task<DiskHealth> ReadAsync(string device, CancellationToken cancellation) =>
        // smartctl ends with a code whose bits tell what it found, even when it read the disk: the report says it all
        SmartReport.Parse(await shell.RunAsync("sh", ["-c", "smartctl -j -a -n standby \"$1\" || true", "sh", device], null, cancellation));

    /// <summary>
    /// The names of the archives the output of <c>zpool import</c> lists that can be imported: those online, or degraded
    /// by a missing disk they tolerate
    /// </summary>
    /// <param name="output">The output</param>
    /// <returns>The names</returns>
    internal static IReadOnlyList<string> ImportListing(string output) =>
        PoolLine().Matches(output)
            .Where(match => match.Groups[2].Value is Archive.Online or "DEGRADED")
            .Select(match => match.Groups[1].Value)
            .ToList();

    #endregion

    #region Private methods

    /// <summary>
    /// The line of <c>zpool import</c> that names an archive, up to the line of its state
    /// </summary>
    /// <returns>The expression</returns>
    [GeneratedRegex(@"^\s*pool:\s*(\S+)\s*$(?:\n(?!\s*pool:).*$)*?\n\s*state:\s*(\S+)\s*$", RegexOptions.Multiline)]
    private static partial Regex PoolLine();

    #endregion
}
