using System.Formats.Tar;
using System.Text;
using LuxOs.Panel.Backup;
using LuxOs.Panel.Configuration;
using LuxOs.Panel.Storage;
using ZstdSharp;

namespace LuxOs.Panel.Tests;

/// <summary>
/// What a backup holds, its archive written and restored on real files, its name, how many stay, when it runs and the
/// versions that restore it
/// </summary>
public sealed class BackupTests : IDisposable
{
    #region Static fields

    /// <summary>
    /// What a backup leaves out
    /// </summary>
    private static readonly BackupSelection s_selection =
        new BackupSelection(Machines.Catalog(new PanelOptions(), Machines.Pc));

    #endregion

    #region Fields

    /// <summary>
    /// A folder of the test, deleted at its end
    /// </summary>
    private readonly string _folder = Directory.CreateTempSubdirectory("lux-backup-test-").FullName;

    #endregion

    #region Public methods

    /// <inheritdoc />
    public void Dispose()
    {
        Directory.Delete(this._folder, true);
    }

    /// <summary>
    /// The programs of Roon Server and LuxPlayer, the caches and logs of the media servers, the sound card of the board and the
    /// working folders of the panel stay out; the databases, the preferences, the playlists and the panel's own settings go in
    /// </summary>
    [Theory]
    [InlineData("roon/app", true)]
    [InlineData("roon/app/RoonServer/Server/RoonServer", true)]
    [InlineData("roon/database/RoonServer/Cache/images", true)]
    [InlineData("roon/database/RoonServer/Logs/RoonServer_log.txt", true)]
    [InlineData("roon/database/RAATServer/Logs", true)]
    [InlineData("lms/config/cache/library.db", true)]
    [InlineData("lms/config/cache/artwork.db", true)]
    [InlineData("lms/config/cache/InstalledPluginsOld/a.pm", true)]
    [InlineData("lms/config/logs/server.log", true)]
    [InlineData("navidrome/cache/images/a", true)]
    [InlineData("jellyfin/cache/transcodes/a.ts", true)]
    [InlineData("jellyfin/config/log/log_20261231.log", true)]
    [InlineData("plex/transcode/Transcode/Sessions", true)]
    [InlineData("plex/config/Library/Application Support/Plex Media Server/Cache/PhotoTranscoder/a.jpg", true)]
    [InlineData("plex/config/Library/Application Support/Plex Media Server/Logs/Plex Media Server.log", true)]
    [InlineData("luxos.upload/bundle.raucb", true)]
    [InlineData("luxos.download/luxos-1.2.0.raucb", true)]
    [InlineData("panel/share-test", true)]
    [InlineData("ssh/authorized_keys", true)]
    [InlineData("console/services.json", true)]
    [InlineData("panel/backup-stopped.json", true)]
    [InlineData("luxplayer/luxplayer", true)]
    [InlineData("sound-card", true)]
    [InlineData("roon/database/RoonServer/Database/Core/abc", false)]
    [InlineData("roon/application", false)]
    [InlineData("lms/config/prefs/server.prefs", false)]
    [InlineData("lms/playlist/Evening.m3u", false)]
    [InlineData("lms/config/cache", false)]
    [InlineData("lms/config/cache/InstalledPlugins/Plugins/AutoRescan/install.xml", false)]
    [InlineData("lms/config/cache/DownloadedPlugins/AutoRescan.zip", false)]
    [InlineData("navidrome/navidrome.db", false)]
    [InlineData("jellyfin/config/data/jellyfin.db", false)]
    [InlineData("plex/config/Library/Application Support/Plex Media Server/Preferences.xml", false)]
    [InlineData("plex/config/Library/Application Support/Plex Media Server/Plug-in Support/Databases/com.plexapp.plugins.library.db", false)]
    [InlineData("appliance.json", false)]
    [InlineData("panel/backup.json", false)]
    [InlineData("acme/music.example.org_ecc/music.example.org.key", false)]
    [InlineData("luxplayer-state/player-id", false)]
    [InlineData("luxplayer.env", false)]
    public void Selection(string relative, bool excluded)
    {
        Assert.Equal(excluded, s_selection.Excluded(relative));
    }

    /// <summary>
    /// A share whose protocol was never chosen is the SMB share its form shows, with its user and password; the file of
    /// the settings holds what it always did
    /// </summary>
    [Fact]
    public void ShareWithoutAProtocolIsSmb()
    {
        BackupDestination destination = new BackupDestination(
            BackupDestinationKind.Share, null, " nas ", "backups", "me", "secret");

        NetworkShare expected = new NetworkShare(ShareProtocol.Smb, "nas", "backups", new ShareCredentials("me", "secret"));
        Assert.Equal(expected, destination.Share);
        Assert.True(destination.Complete);
        Assert.DoesNotContain("fields", System.Text.Json.JsonSerializer.Serialize(destination), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// A backup written from a data folder and restored into an empty one gives back its files, folders, links and
    /// modes, without what the backup leaves out, and its manifest reads before the data; a folder skipped stays in it
    /// </summary>
    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task ArchiveRoundTrip()
    {
        string source = Directory.CreateDirectory(Path.Combine(this._folder, "source")).FullName;
        Write(source, "appliance.json", "{\"hostName\":\"lux-salotto\"}");
        Write(source, "lms/playlist/Sera.m3u", "#EXTM3U\n/srv/music/a.flac\n");
        Write(source, "lms/config/prefs/server.prefs", "language: IT\n");
        Write(source, "lms/config/cache/library.db", new string('x', 4096));
        Write(source, "lms/config/cache/InstalledPlugins/Plugins/AutoRescan/install.xml", "<extension/>");
        Write(source, "roon/app/RoonServer/Server/RoonServer", "binary");
        Write(source, "roon/database/RoonServer/Database/Core/core.db", "core");
        Write(source, "panel/credentials/srv-music-nas.mount", "username=me\npassword=secret\n");
        Directory.CreateDirectory(Path.Combine(source, "luxdsp/empty"));
        File.SetUnixFileMode(Path.Combine(source, "panel/credentials/srv-music-nas.mount"), UnixFileMode.UserRead | UnixFileMode.UserWrite);
        File.SetUnixFileMode(Path.Combine(source, "panel/credentials"), UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        File.CreateSymbolicLink(Path.Combine(source, "lms/current.m3u"), "playlist/Sera.m3u");
        DateTimeOffset created = new DateTimeOffset(2026, 12, 20, 3, 0, 0, TimeSpan.Zero);

        string file = Path.Combine(this._folder, "backup.tar.zst");
        await using (FileStream output = File.Create(file))
            await BackupArchive.WriteAsync(output, new BackupManifest("lux-salotto", "0.4.0", created), source, s_selection, CancellationToken.None);

        BackupManifest read;
        await using (FileStream input = File.OpenRead(file))
            read = await BackupArchive.ReadManifestAsync(input, CancellationToken.None);
        Assert.Equal(new BackupManifest("lux-salotto", "0.4.0", created), read);

        string target = Directory.CreateDirectory(Path.Combine(this._folder, "target")).FullName;
        await using (FileStream input = File.OpenRead(file))
            await BackupArchive.ExtractAsync(input, target, [], CancellationToken.None);

        Assert.Equal("{\"hostName\":\"lux-salotto\"}", File.ReadAllText(Path.Combine(target, "appliance.json")));
        Assert.Equal("#EXTM3U\n/srv/music/a.flac\n", File.ReadAllText(Path.Combine(target, "lms/playlist/Sera.m3u")));
        Assert.Equal("language: IT\n", File.ReadAllText(Path.Combine(target, "lms/config/prefs/server.prefs")));
        Assert.Equal("core", File.ReadAllText(Path.Combine(target, "roon/database/RoonServer/Database/Core/core.db")));
        Assert.True(Directory.Exists(Path.Combine(target, "luxdsp/empty")));
        Assert.False(File.Exists(Path.Combine(target, "lms/config/cache/library.db")));
        Assert.Equal("<extension/>", File.ReadAllText(Path.Combine(target, "lms/config/cache/InstalledPlugins/Plugins/AutoRescan/install.xml")));
        Assert.False(Directory.Exists(Path.Combine(target, "roon/app")));
        Assert.Equal("playlist/Sera.m3u", new FileInfo(Path.Combine(target, "lms/current.m3u")).LinkTarget);
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(Path.Combine(target, "panel/credentials/srv-music-nas.mount")));
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(Path.Combine(target, "panel/credentials")));

        string board = Directory.CreateDirectory(Path.Combine(this._folder, "board")).FullName;
        await using (FileStream input = File.OpenRead(file))
            await BackupArchive.ExtractAsync(input, board, [Path.Combine(board, "roon")], CancellationToken.None);
        Assert.Equal(["appliance.json", "lms", "luxdsp", "panel"], Directory.EnumerateFileSystemEntries(board).Select(Path.GetFileName).Order());
    }

    /// <summary>
    /// A restore cut short leaves the configuration of the appliance as it was, so its setup is still to complete
    /// </summary>
    [Fact]
    public async Task InterruptedRestoreKeepsTheConfiguration()
    {
        string source = Directory.CreateDirectory(Path.Combine(this._folder, "source")).FullName;
        Write(source, "appliance.json", "backup");
        Write(source, "appliance.json.restored", "left by another restore");
        Write(source, "lms/database.db", Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(3_000_000)));
        await using MemoryStream archive = new MemoryStream();
        await BackupArchive.WriteAsync(archive, new BackupManifest("lux", "0.4.0", DateTimeOffset.UtcNow), source, s_selection, CancellationToken.None);
        string target = Directory.CreateDirectory(Path.Combine(this._folder, "target")).FullName;
        Write(target, "appliance.json", "setup");

        await using MemoryStream half = new MemoryStream(archive.ToArray()[..(int)(archive.Length / 2)]);
        await Assert.ThrowsAnyAsync<Exception>(() => BackupArchive.ExtractAsync(half, target, [], CancellationToken.None));
        Assert.Equal("setup", await File.ReadAllTextAsync(Path.Combine(target, "appliance.json")));

        archive.Position = 0;
        await BackupArchive.ExtractAsync(archive, target, [], CancellationToken.None);
        Assert.Equal("backup", await File.ReadAllTextAsync(Path.Combine(target, "appliance.json")));
        Assert.Equal(["appliance.json", "lms"], Directory.EnumerateFileSystemEntries(target).Select(Path.GetFileName).Order());
    }

    /// <summary>
    /// An archive without the manifest first, or with an entry that leads outside the data, directly or through a link,
    /// is refused before anything is written outside
    /// </summary>
    [Fact]
    public async Task ForeignArchivesAreRefused()
    {
        string target = Directory.CreateDirectory(Path.Combine(this._folder, "target")).FullName;
        string outside = Path.Combine(this._folder, "outside");

        await Assert.ThrowsAsync<InvalidDataException>(() => ExtractAsync(target, [new PaxTarEntry(TarEntryType.RegularFile, "lux/a.txt")]));
        await Assert.ThrowsAsync<InvalidDataException>(() => ExtractAsync(target, [Manifest(), FileEntry("lux/../outside/escaped.txt")]));
        await Assert.ThrowsAsync<InvalidDataException>(() => ExtractAsync(target, [Manifest(), new PaxTarEntry(TarEntryType.SymbolicLink, "lux/link") { LinkName = outside }, FileEntry("lux/link/escaped.txt")]));
        Assert.False(File.Exists(Path.Combine(outside, "escaped.txt")));

        await using MemoryStream plain = new MemoryStream(Encoding.UTF8.GetBytes("not an archive"));
        await Assert.ThrowsAsync<InvalidDataException>(() => BackupArchive.ReadManifestAsync(plain, CancellationToken.None));
    }

    /// <summary>
    /// A backup restores on the same version of Lux OS or a newer one, never on an older one
    /// </summary>
    [Theory]
    [InlineData("0.4.0", "0.4.0", true)]
    [InlineData("0.4.0", "0.5.1", true)]
    [InlineData("0.4.0", "1.0.0", true)]
    [InlineData("0.5.0", "0.4.9", false)]
    [InlineData("1.0.0", "0.9.0", false)]
    [InlineData("garbage", "1.0.0", false)]
    public void VersionCompatibility(string made, string running, bool restores)
    {
        Assert.Equal(restores, new BackupManifest("lux", made, DateTimeOffset.UnixEpoch).RestoresOn(running));
    }

    /// <summary>
    /// The name of a backup carries its host name and its time in UTC, and reads back; other files are not backups
    /// </summary>
    [Fact]
    public void FileNames()
    {
        DateTimeOffset created = new DateTimeOffset(2026, 12, 20, 4, 5, 6, TimeSpan.FromHours(1));

        string name = BackupFile.NameFor("lux-salotto", created);

        Assert.Equal("lux-backup-lux-salotto-20261220T030506Z.tar.zst", name);
        Assert.Equal(new BackupFile(name, "lux-salotto", created.ToUniversalTime(), 1234), BackupFile.Parse(name, 1234));
        Assert.Null(BackupFile.Parse("lux-backup-lux-salotto-20261220T030506Z.tar.zst.partial", 1));
        Assert.Null(BackupFile.Parse("notes.txt", 1));
    }

    /// <summary>
    /// Only the newest backups of the appliance stay; those of other appliances at the same destination are left alone
    /// </summary>
    [Fact]
    public void RetentionKeepsTheNewest()
    {
        DateTimeOffset start = new DateTimeOffset(2026, 11, 1, 3, 0, 0, TimeSpan.Zero);
        List<BackupFile> files = Enumerable.Range(0, 6)
            .Select(week => BackupFile.Parse(BackupFile.NameFor("lux-salotto", start.AddDays(7 * week)), 1)!)
            .Append(BackupFile.Parse(BackupFile.NameFor("lux-studio", start), 1)!)
            .ToList();

        IReadOnlyList<BackupFile> expired = BackupFile.Expired(files, "lux-salotto", 4);

        Assert.Equal([start.AddDays(7), start], expired.Select(file => file.Created));
        Assert.Equal(5, BackupFile.Expired(files, "lux-salotto", 0).Count);
    }

    /// <summary>
    /// The weekly schedule runs on its day at its hour in the time zone of the appliance, the daily one the next time the
    /// hour comes; an hour the clocks skip runs an hour later
    /// </summary>
    [Fact]
    public void ScheduleFindsTheNextRun()
    {
        TimeZoneInfo rome = TimeZoneInfo.FindSystemTimeZoneById("Europe/Rome");
        BackupSchedule weekly = BackupSchedule.Default;
        BackupSchedule daily = new BackupSchedule(BackupFrequency.Daily, DayOfWeek.Monday, 3);

        // Tuesday 22 December 2026, 10:00 in Rome
        DateTimeOffset tuesday = new DateTimeOffset(2026, 12, 22, 10, 0, 0, TimeSpan.FromHours(1));
        Assert.Equal(new DateTimeOffset(2026, 12, 27, 3, 0, 0, TimeSpan.FromHours(1)), weekly.Next(tuesday, rome));
        Assert.Equal(new DateTimeOffset(2026, 12, 23, 3, 0, 0, TimeSpan.FromHours(1)), daily.Next(tuesday, rome));

        // Sunday 27 December at 03:00 is past the run of that hour: the next is a week later
        Assert.Equal(new DateTimeOffset(2027, 1, 3, 3, 0, 0, TimeSpan.FromHours(1)), weekly.Next(new DateTimeOffset(2026, 12, 27, 3, 0, 0, TimeSpan.FromHours(1)), rome));

        // On 28 March 2027 the clocks in Rome go from 02:00 to 03:00
        BackupSchedule skipped = new BackupSchedule(BackupFrequency.Daily, DayOfWeek.Sunday, 2);
        Assert.Equal(new DateTimeOffset(2027, 3, 28, 3, 0, 0, TimeSpan.FromHours(2)), skipped.Next(new DateTimeOffset(2027, 3, 27, 12, 0, 0, TimeSpan.FromHours(1)), rome));
    }

    #endregion

    #region Private methods

    /// <summary>
    /// Writes a file under a folder, with its folders
    /// </summary>
    /// <param name="root">The folder</param>
    /// <param name="relative">The path of the file under it</param>
    /// <param name="text">Its content</param>
    private static void Write(string root, string relative, string text)
    {
        string path = Path.Combine(root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    /// <summary>
    /// The manifest entry of a backup
    /// </summary>
    /// <returns>The entry</returns>
    private static PaxTarEntry Manifest() => new PaxTarEntry(TarEntryType.RegularFile, "lux-backup.json")
    {
        DataStream = new MemoryStream(Encoding.UTF8.GetBytes("{\"hostName\":\"lux\",\"version\":\"0.1.0\",\"created\":\"2026-12-20T03:00:00+00:00\",\"format\":1}")),
    };

    /// <summary>
    /// A file entry with some content
    /// </summary>
    /// <param name="name">Its name in the archive</param>
    /// <returns>The entry</returns>
    private static PaxTarEntry FileEntry(string name) => new PaxTarEntry(TarEntryType.RegularFile, name) { DataStream = new MemoryStream("escaped"u8.ToArray()) };

    /// <summary>
    /// Restores an archive made of some entries into a folder
    /// </summary>
    /// <param name="target">The folder</param>
    /// <param name="entries">The entries</param>
    /// <returns>A task that completes when the archive is restored or refused</returns>
    private static async Task ExtractAsync(string target, IEnumerable<PaxTarEntry> entries)
    {
        MemoryStream archive = new MemoryStream();
        await using (CompressionStream compressed = new CompressionStream(archive, 3, leaveOpen: true))
        await using (TarWriter writer = new TarWriter(compressed, TarEntryFormat.Pax, leaveOpen: true))
        {
            foreach (PaxTarEntry entry in entries)
                await writer.WriteEntryAsync(entry);
        }
        archive.Position = 0;
        await BackupArchive.ExtractAsync(archive, target, [], CancellationToken.None);
    }

    #endregion
}
