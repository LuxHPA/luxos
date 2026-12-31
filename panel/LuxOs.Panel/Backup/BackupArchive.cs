using System.Formats.Tar;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using LuxOs.Panel.Releases;
using LuxOs.Panel.Setup;
using ZstdSharp;

namespace LuxOs.Panel.Backup;

/// <summary>
/// The archive of a backup: a tar archive compressed with zstd, not encrypted, the same for every destination. Its first
/// entry is the manifest, which tells the appliance, the version of Lux OS and the time; then the data of the appliance
/// with their owners and modes, under one folder, without what <see cref="BackupSelection"/> leaves out
/// </summary>
public static class BackupArchive
{
    #region Constants

    /// <summary>
    /// The entry of the manifest
    /// </summary>
    public const string ManifestEntry = "lux-backup.json";

    /// <summary>
    /// The folder of the data in the archive
    /// </summary>
    private const string DataFolder = "lux/";

    /// <summary>
    /// The level of zstd: its default, fast with a good ratio
    /// </summary>
    private const int CompressionLevel = 3;

    #endregion

    #region Static fields

    /// <summary>
    /// The format of the manifest
    /// </summary>
    private static readonly JsonSerializerOptions s_json = new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true };

    #endregion

    #region Public methods

    /// <summary>
    /// Writes the archive of the data of the appliance
    /// </summary>
    /// <param name="output">Where the archive goes; it stays open</param>
    /// <param name="manifest">The manifest</param>
    /// <param name="dataRoot">The folder of the data</param>
    /// <param name="selection">What the backup leaves out</param>
    /// <param name="cancellation">Cancels the writing</param>
    /// <returns>A task that completes when the archive is written</returns>
    public static async Task WriteAsync(
        Stream output, BackupManifest manifest, string dataRoot, BackupSelection selection, CancellationToken cancellation)
    {
        await using CompressionStream compressed = new CompressionStream(output, CompressionLevel, leaveOpen: true);
        await using (TarWriter writer = new TarWriter(compressed, TarEntryFormat.Pax, leaveOpen: true))
        {
            PaxTarEntry entry = new PaxTarEntry(TarEntryType.RegularFile, ManifestEntry)
            {
                DataStream = new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(manifest, s_json)),
                Mode = UnixFileMode.UserRead | UnixFileMode.UserWrite,
                ModificationTime = manifest.Created,
            };
            await writer.WriteEntryAsync(entry, cancellation);

            string root = Path.GetFullPath(dataRoot);
            foreach (string path in Walk(root, root, selection))
            {
                string relative = Path.GetRelativePath(root, path).Replace(Path.DirectorySeparatorChar, '/');
                bool folder = Directory.Exists(path) && new FileInfo(path).LinkTarget is null;
                await writer.WriteEntryAsync(path, DataFolder + relative + (folder ? "/" : string.Empty), cancellation);
            }
        }
    }

    /// <summary>
    /// Reads the manifest of an archive, its first entry
    /// </summary>
    /// <param name="input">The archive</param>
    /// <param name="cancellation">Cancels the reading</param>
    /// <returns>The manifest</returns>
    /// <exception cref="InvalidDataException">The archive is not a backup of Lux OS</exception>
    public static async Task<BackupManifest> ReadManifestAsync(Stream input, CancellationToken cancellation)
    {
        await using DecompressionStream decompressed = new DecompressionStream(input, leaveOpen: true);
        await using TarReader reader = new TarReader(decompressed, leaveOpen: true);
        return await ManifestAsync(reader, cancellation);
    }

    /// <summary>
    /// Restores the data of an archive into the folder of the data, over what is there, with their owners when the panel
    /// runs as root. The configuration of the appliance, which tells whether its setup is complete, takes its place last,
    /// once the rest is on the disk: after a restore cut short the first setup is still to do
    /// </summary>
    /// <param name="input">The archive</param>
    /// <param name="dataRoot">The folder of the data</param>
    /// <param name="skipped">The folders of the data that stay in the archive</param>
    /// <param name="cancellation">Cancels the restore</param>
    /// <returns>The manifest of the archive</returns>
    /// <exception cref="InvalidDataException">The archive is not a backup of Lux OS, or an entry leads outside the folder</exception>
    public static async Task<BackupManifest> ExtractAsync(Stream input, string dataRoot, IReadOnlyList<string> skipped, CancellationToken cancellation)
    {
        await using DecompressionStream decompressed = new DecompressionStream(input, leaveOpen: true);
        await using TarReader reader = new TarReader(decompressed, leaveOpen: true);
        BackupManifest manifest = await ManifestAsync(reader, cancellation);

        string root = Path.GetFullPath(dataRoot) + Path.DirectorySeparatorChar;
        bool owners = !OperatingSystem.IsWindows() && geteuid() == 0;
        string configuration = Path.Combine(root, ApplianceStore.FileName);
        string restored = Path.Combine(root, BackupSelection.RestoredConfiguration);
        File.Delete(restored);
        List<string> left = skipped.Select(Path.GetFullPath).ToList();
        List<(string Path, TarEntry Entry)> folders = [];
        while (await reader.GetNextEntryAsync(true, cancellation) is TarEntry entry)
        {
            if (!entry.Name.StartsWith(DataFolder, StringComparison.Ordinal) || entry.Name.Length == DataFolder.Length)
                continue;
            string target = Path.GetFullPath(Path.Combine(root, entry.Name[DataFolder.Length..].TrimEnd('/')));
            if (!target.StartsWith(root, StringComparison.Ordinal) || ThroughLink(root, Path.GetDirectoryName(target)!))
                throw new InvalidDataException($"{entry.Name} leads outside the data");
            if (left.Any(folder => BackupSelection.Within(target, folder)))
                continue;

            if (target == configuration)
                target = restored;

            switch (entry.EntryType)
            {
                case TarEntryType.Directory:
                    Directory.CreateDirectory(target);
                    folders.Add((target, entry));
                    break;
                case TarEntryType.SymbolicLink:
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    if (File.Exists(target) || Directory.Exists(target) || new FileInfo(target).LinkTarget is not null)
                        File.Delete(target);
                    File.CreateSymbolicLink(target, entry.LinkName);
                    break;
                case TarEntryType.RegularFile or TarEntryType.V7RegularFile:
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    // A link in place of the file is replaced, not written through
                    if (new FileInfo(target).LinkTarget is not null)
                        File.Delete(target);
                    await entry.ExtractToFileAsync(target, true, cancellation);
                    break;
                default:
                    continue;
            }
            if (owners && entry is PosixTarEntry posix)
                lchown(target, posix.Uid, posix.Gid);
        }

        // The modes and times of the folders go last, once nothing is written in them
        foreach ((string path, TarEntry entry) in Enumerable.Reverse(folders))
        {
            if (!OperatingSystem.IsWindows())
                File.SetUnixFileMode(path, entry.Mode);
            Directory.SetLastWriteTimeUtc(path, entry.ModificationTime.UtcDateTime);
        }

        if (!OperatingSystem.IsWindows())
            sync();
        if (File.Exists(restored))
            File.Move(restored, configuration, true);
        return manifest;
    }

    #endregion

    #region Private methods

    /// <summary>
    /// Reads the manifest, which has to be the first entry
    /// </summary>
    /// <param name="reader">The reader of the archive</param>
    /// <param name="cancellation">Cancels the reading</param>
    /// <returns>The manifest</returns>
    private static async Task<BackupManifest> ManifestAsync(TarReader reader, CancellationToken cancellation)
    {
        try
        {
            if (await reader.GetNextEntryAsync(true, cancellation) is not { Name: ManifestEntry, DataStream: Stream data })
                throw new InvalidDataException("the archive is not a Lux OS backup");
            return await JsonSerializer.DeserializeAsync<BackupManifest>(data, s_json, cancellation)
                   ?? throw new InvalidDataException("the archive is not a Lux OS backup");
        }
        catch (Exception error) when (error is ZstdException or FormatException or JsonException)
        {
            throw new InvalidDataException("the archive is not a Lux OS backup", error);
        }
    }

    /// <summary>
    /// Whether a folder under the data, or one of the folders above it, is a link, through which an entry would be
    /// written elsewhere
    /// </summary>
    /// <param name="root">The folder of the data, with its separator at the end</param>
    /// <param name="folder">The folder</param>
    /// <returns>Whether the path passes through a link</returns>
    private static bool ThroughLink(string root, string folder)
    {
        for (string? current = folder; current is not null && current.Length >= root.Length; current = Path.GetDirectoryName(current))
        {
            if (new DirectoryInfo(current).LinkTarget is not null)
                return true;
        }
        return false;
    }

    /// <summary>
    /// The folders, files and links under a folder, each folder before what it holds, in the order of their names,
    /// without what the backup leaves out; the links are not followed
    /// </summary>
    /// <param name="root">The folder of the data</param>
    /// <param name="folder">The folder walked</param>
    /// <param name="selection">What the backup leaves out</param>
    /// <returns>The paths</returns>
    private static IEnumerable<string> Walk(string root, string folder, BackupSelection selection)
    {
        foreach (string path in Directory.EnumerateFileSystemEntries(folder).Order(StringComparer.Ordinal))
        {
            if (selection.Excluded(Path.GetRelativePath(root, path).Replace(Path.DirectorySeparatorChar, '/')))
                continue;
            yield return path;
            if (new FileInfo(path).LinkTarget is null && Directory.Exists(path))
            {
                foreach (string inner in Walk(root, path, selection))
                    yield return inner;
            }
        }
    }

    /// <summary>
    /// The effective user of the process
    /// </summary>
    /// <returns>The user identifier</returns>
    [DllImport("libc")]
    private static extern uint geteuid();

    /// <summary>
    /// Writes to the disks what the kernel still holds in memory
    /// </summary>
    [DllImport("libc")]
    private static extern void sync();

    /// <summary>
    /// Gives a file, or a link itself, an owner and a group
    /// </summary>
    /// <param name="path">The path</param>
    /// <param name="owner">The user identifier</param>
    /// <param name="group">The group identifier</param>
    /// <returns>Zero, or -1 on an error</returns>
    [DllImport("libc", SetLastError = true)]
    private static extern int lchown([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int owner, int group);

    #endregion
}

/// <summary>
/// What a backup says of itself
/// </summary>
/// <param name="HostName">The host name of the appliance it comes from</param>
/// <param name="Version">The version of Lux OS that made it</param>
/// <param name="Created">When it was made</param>
public sealed record BackupManifest(string HostName, string Version, DateTimeOffset Created)
{
    #region Public methods

    /// <summary>
    /// Whether the backup restores on a version of Lux OS: the same version or a newer one
    /// </summary>
    /// <param name="running">The version that restores it</param>
    /// <returns>Whether it restores</returns>
    public bool RestoresOn(string running) =>
        SemanticVersion.TryParse(this.Version, out SemanticVersion made)
        && SemanticVersion.TryParse(running, out SemanticVersion current)
        && made <= current;

    #endregion

    #region Properties

    /// <summary>
    /// The format of the archive
    /// </summary>
    [JsonInclude]
    public int Format { get; init; } = 1;

    #endregion
}
