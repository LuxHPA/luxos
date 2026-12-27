using System.Formats.Tar;
using System.IO.Compression;
using LuxOs.Commands;
using LuxOs.Panel.Catalog;
using LuxOs.Panel.Configuration;
using LuxOs.Panel.HostSystem;
using LuxOs.Panel.Releases;
using Microsoft.Extensions.Options;

namespace LuxOs.Panel.Player;

/// <summary>
/// LuxPlayer, native on the host: the archive of a release, checked against the checksums of the release and unpacked in
/// its folder of the data root in place of the previous version, which is deleted. The service manager of the host runs
/// it, from the unit of the system image; the identity of the player lives outside the folder and survives
/// </summary>
public sealed class LuxPlayerInstaller : ILuxComponent
{
    #region Constants

    /// <summary>
    /// The executable of the player in its folder
    /// </summary>
    private const string Executable = "luxplayer";

    /// <summary>
    /// The file of the folder that holds the version installed
    /// </summary>
    private const string VersionFile = "version";

    /// <summary>
    /// The folder of the archive in a release
    /// </summary>
    private const string ArchiveFolder = "luxplayer";

    #endregion

    #region Fields

    /// <summary>
    /// The client that downloads the release
    /// </summary>
    private readonly HttpClient _http;

    /// <summary>
    /// The service manager of the host
    /// </summary>
    private readonly IUnitManager _units;

    /// <summary>
    /// The settings of the panel
    /// </summary>
    private readonly PanelOptions _options;

    /// <summary>
    /// The LuxPlayer archive of this system
    /// </summary>
    private readonly string _asset;

    #endregion

    #region Constructor

    /// <summary>
    /// Creates the installer
    /// </summary>
    /// <param name="http">The client that downloads the release</param>
    /// <param name="units">The service manager of the host</param>
    /// <param name="options">The settings of the panel</param>
    /// <param name="platform">The machine of the appliance, with its LuxPlayer archive</param>
    public LuxPlayerInstaller(HttpClient http, IUnitManager units, IOptions<PanelOptions> options, HostPlatform platform)
    {
        this._http = http;
        this._units = units;
        this._options = options.Value;
        this._asset = platform.LuxPlayerArchive;
    }

    #endregion

    #region Public methods

    /// <inheritdoc />
    public Task<SemanticVersion?> InstalledVersionAsync(CancellationToken cancellation)
    {
        string version = Path.Combine(this.Folder, VersionFile);
        return Task.FromResult<SemanticVersion?>(
            File.Exists(Path.Combine(this.Folder, Executable)) && File.Exists(version)
            && SemanticVersion.TryParse(File.ReadAllText(version).Trim(), out SemanticVersion installed)
                ? installed
                : null);
    }

    /// <inheritdoc />
    public async Task InstallAsync(LuxRelease release, CancellationToken cancellation)
    {
        SemanticVersion version = release.VersionOf(this.Id) ?? throw new InvalidOperationException("LuxPlayer has not been released");
        if (release.PlayerArchive is null || release.PlayerChecksums is null)
            throw new InvalidOperationException($"LuxPlayer {version} has no {this._asset} with {LuxReleases.ChecksumsAsset}");

        string work = Path.Combine(this._options.DataRoot, "luxplayer.download");
        if (Directory.Exists(work))
            Directory.Delete(work, true);
        Directory.CreateDirectory(work);
        try
        {
            ChecksumList checksums = ChecksumList.Parse(await this._http.GetStringAsync(release.PlayerChecksums, cancellation));
            string archive = Path.Combine(work, this._asset);
            await new FileDownload(this._http).DownloadAsync(release.PlayerArchive, archive, _ => { }, cancellation);
            await using (FileStream file = File.OpenRead(archive))
                await checksums.VerifyAsync(this._asset, file, cancellation);

            string unpacked = Path.Combine(work, "unpacked");
            await Unpack(archive, unpacked, cancellation);
            string staged = Path.Combine(unpacked, ArchiveFolder);
            if (!File.Exists(Path.Combine(staged, Executable)))
                throw new InvalidDataException($"{this._asset} has no {ArchiveFolder}/{Executable}");
            await File.WriteAllTextAsync(Path.Combine(staged, VersionFile), version.ToString(), cancellation);
            // The new player is on the disk before the old one goes
            await HostShell.CompleteAsync("sync", Programs.Start("sync", ["-f", staged]), null, cancellation);

            await this._units.StopAsync(this._options.LuxPlayerUnit);
            if (Directory.Exists(this.Folder))
                Directory.Delete(this.Folder, true);
            Directory.Move(staged, this.Folder);
            await this.RestartAsync();
        }
        finally
        {
            Directory.Delete(work, true);
        }
    }

    /// <summary>
    /// Restarts the player, or starts it when it does not run
    /// </summary>
    /// <returns>A task that completes when the restart is asked</returns>
    public Task RestartAsync() => this._units.RestartAsync(this._options.LuxPlayerUnit);

    /// <summary>
    /// Stops the player and deletes its folder
    /// </summary>
    /// <returns>A task that completes when the player is gone</returns>
    public async Task UninstallAsync()
    {
        await this._units.StopAsync(this._options.LuxPlayerUnit);
        Directory.Delete(this.Folder, true);
    }

    /// <summary>
    /// Unpacks a gzip-compressed tar archive into an empty folder; an entry that leads outside the folder stops it
    /// </summary>
    /// <param name="archive">The archive</param>
    /// <param name="destination">The folder, created if missing</param>
    /// <param name="cancellation">Cancels the unpacking</param>
    /// <returns>A task that completes when the archive is unpacked</returns>
    internal static async Task Unpack(string archive, string destination, CancellationToken cancellation)
    {
        Directory.CreateDirectory(destination);
        await using FileStream file = File.OpenRead(archive);
        await using GZipStream gzip = new GZipStream(file, CompressionMode.Decompress);
        await TarFile.ExtractToDirectoryAsync(gzip, destination, overwriteFiles: false, cancellation);
    }

    #endregion

    #region Properties

    /// <inheritdoc />
    public ServiceId Id => ServiceId.LuxPlayer;

    /// <summary>
    /// The folder of the player
    /// </summary>
    public string Folder => Path.Combine(this._options.DataRoot, "luxplayer");

    #endregion
}
