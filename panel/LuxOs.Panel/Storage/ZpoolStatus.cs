using System.Text.Json;

namespace LuxOs.Panel.Storage;

/// <summary>
/// The archives as <c>zpool status -j --json-int -p</c> describes them, with numbers as integers and times in seconds
/// since 1970
/// </summary>
public static class ZpoolStatus
{
    #region Static fields

    /// <summary>
    /// The arguments of <c>zpool</c> whose output <see cref="Parse"/> reads
    /// </summary>
    public static readonly IReadOnlyList<string> Arguments = ["status", "-j", "--json-int", "-p"];

    #endregion

    #region Public methods

    /// <summary>
    /// The archives of the output, in its order
    /// </summary>
    /// <param name="json">The output</param>
    /// <returns>The archives</returns>
    public static IReadOnlyList<Archive> Parse(string json)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        List<Archive> archives = [];
        if (!document.RootElement.TryGetProperty("pools", out JsonElement pools))
            return archives;

        foreach (JsonProperty entry in pools.EnumerateObject())
        {
            JsonElement pool = entry.Value;
            string name = Text(pool, "name") ?? entry.Name;
            JsonElement root = pool.GetProperty("vdevs").EnumerateObject().First().Value;
            List<ArchiveGroup> groups = [];
            foreach (JsonElement top in Children(root))
            {
                if (Text(top, "class") is string kind && kind != "normal")
                    continue;
                string type = Text(top, "vdev_type")!;
                groups.Add(type is "disk" or "file"
                    ? new ArchiveGroup(Text(top, "name")!, "disk", Text(top, "state")!, [Member(top, false)])
                    : new ArchiveGroup(Text(top, "name")!, type, Text(top, "state")!, Leaves(top, false).ToList()));
            }

            archives.Add(new Archive(
                name,
                Text(pool, "pool_guid") ?? string.Empty,
                Text(pool, "state")!,
                groups,
                pool.TryGetProperty("scan_stats", out JsonElement scan) ? Scan(scan) : null,
                pool.TryGetProperty("raidz_expand_stats", out JsonElement expansion) ? Expansion(expansion) : null,
                Number(pool, "error_count"),
                Number(root, "alloc_space"),
                Number(root, "total_space")));
        }
        return archives;
    }

    #endregion

    #region Private methods

    /// <summary>
    /// The disks under a group, with the old and the new disk of a replacement or a spare marked as such
    /// </summary>
    /// <param name="vdev">The group</param>
    /// <param name="replacing">Whether the group is a replacement</param>
    /// <returns>The disks</returns>
    private static IEnumerable<ArchiveMember> Leaves(JsonElement vdev, bool replacing)
    {
        foreach (JsonElement child in Children(vdev))
        {
            if (child.TryGetProperty("vdevs", out _))
            {
                foreach (ArchiveMember member in Leaves(child, Text(child, "vdev_type") is "replacing" or "spare"))
                    yield return member;
            }
            else
                yield return Member(child, replacing);
        }
    }

    /// <summary>
    /// A disk of the pool
    /// </summary>
    /// <param name="vdev">Its entry</param>
    /// <param name="replacing">Whether it belongs to a replacement</param>
    /// <returns>The disk</returns>
    private static ArchiveMember Member(JsonElement vdev, bool replacing) => new ArchiveMember(
        Text(vdev, "name")!,
        Text(vdev, "guid") ?? string.Empty,
        Text(vdev, "path") ?? Text(vdev, "was"),
        Text(vdev, "state")!,
        vdev.TryGetProperty("rep_dev_size", out _) ? Number(vdev, "rep_dev_size") : null,
        Number(vdev, "read_errors") + Number(vdev, "write_errors") + Number(vdev, "checksum_errors"),
        replacing);

    /// <summary>
    /// A scrub or a resilver
    /// </summary>
    /// <param name="scan">Its entry</param>
    /// <returns>The scan, none when the pool never had one</returns>
    private static ArchiveScan? Scan(JsonElement scan) => Text(scan, "function") is "SCRUB" or "RESILVER"
        ? new ArchiveScan(
            Text(scan, "function")!,
            Text(scan, "state")!,
            Time(scan, "start_time"),
            Time(scan, "end_time"),
            Number(scan, "to_examine"),
            Number(scan, "skipped"),
            Number(scan, "issued"),
            Number(scan, "errors"),
            Number(scan, "processed"),
            Time(scan, "pass_start"),
            Number(scan, "issued_bytes_per_scan"),
            Number(scan, "scrub_spent_paused"))
        : null;

    /// <summary>
    /// An expansion of a RAIDZ group
    /// </summary>
    /// <param name="expansion">Its entry</param>
    /// <returns>The expansion, none when the pool never had one</returns>
    private static ArchiveExpansion? Expansion(JsonElement expansion) => Text(expansion, "state") is "SCANNING" or "FINISHED"
        ? new ArchiveExpansion(Text(expansion, "state")!, Time(expansion, "start_time"), Number(expansion, "to_reflow"), Number(expansion, "reflowed"))
        : null;

    /// <summary>
    /// The groups or disks under an entry
    /// </summary>
    /// <param name="vdev">The entry</param>
    /// <returns>The entries under it</returns>
    private static IEnumerable<JsonElement> Children(JsonElement vdev) =>
        vdev.TryGetProperty("vdevs", out JsonElement children) ? children.EnumerateObject().Select(child => child.Value) : [];

    /// <summary>
    /// A field as text, numbers included
    /// </summary>
    /// <param name="element">The entry</param>
    /// <param name="name">The field</param>
    /// <returns>The text, or <see langword="null"/> when the field is missing</returns>
    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out JsonElement value)
            ? value.ValueKind == JsonValueKind.String ? value.GetString() : value.GetRawText()
            : null;

    /// <summary>
    /// A field as a number, zero when missing
    /// </summary>
    /// <param name="element">The entry</param>
    /// <param name="name">The field</param>
    /// <returns>The number</returns>
    private static long Number(JsonElement element, string name) =>
        element.TryGetProperty(name, out JsonElement value)
            ? value.ValueKind == JsonValueKind.Number ? (long)value.GetUInt64() : long.Parse(value.GetString()!, System.Globalization.CultureInfo.InvariantCulture)
            : 0;

    /// <summary>
    /// A field as a time in seconds since 1970, none when missing or zero
    /// </summary>
    /// <param name="element">The entry</param>
    /// <param name="name">The field</param>
    /// <returns>The time</returns>
    private static DateTimeOffset? Time(JsonElement element, string name) =>
        Number(element, name) is > 0 and var seconds ? DateTimeOffset.FromUnixTimeSeconds(seconds) : null;

    #endregion
}
