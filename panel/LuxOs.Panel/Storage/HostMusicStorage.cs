using LuxOs.Panel.Configuration;
using LuxOs.Panel.HostSystem;
using LuxOs.Panel.Player;
using Microsoft.Extensions.Options;

namespace LuxOs.Panel.Storage;

/// <summary>
/// The music storage of the host: mount units of systemd in the folder of the units of the host, ZFS archives with the
/// tools of the host, the share with Samba of the host. The credentials of the shares are files of the data of the
/// appliance readable by root only
/// </summary>
public sealed class HostMusicStorage : IMusicStorage
{
    #region Constants

    /// <summary>
    /// The comment of the accounts Lux OS creates for the music share, which tells them from the other accounts
    /// </summary>
    private const string ShareUserComment = "Lux OS music share";

    /// <summary>
    /// Creates the account of the share, without a home and a shell, and takes an existing account only when Lux OS
    /// created it for the share: its name in <c>$1</c>, the comment of such accounts in <c>$2</c>
    /// </summary>
    private const string ShareUserScript = """
        if id -u "$1" >/dev/null 2>&1; then
          [ "$(getent passwd "$1" | cut -d: -f5)" = "$2" ] || { echo "the account $1 already exists" >&2; exit 1; }
        else
          useradd --system --no-create-home --home-dir /nonexistent --shell /usr/sbin/nologin --comment "$2" "$1"
        fi
        """;

    /// <summary>
    /// The unit of the Samba server
    /// </summary>
    private const string SambaUnit = "smbd.service";

    #endregion

    #region Static fields

    /// <summary>
    /// The SMB dialects tried, the newest first
    /// </summary>
    private static readonly string[] s_smbVersions = ["3.1.1", "3.0", "2.1", "2.0"];

    /// <summary>
    /// How long a mount has to become active
    /// </summary>
    private static readonly TimeSpan s_mountWait = TimeSpan.FromSeconds(40);

    /// <summary>
    /// How long a test mount of a share may take
    /// </summary>
    private static readonly TimeSpan s_testWait = TimeSpan.FromSeconds(20);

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

    #endregion

    #region Constructor

    /// <summary>
    /// Creates the storage
    /// </summary>
    /// <param name="shell">The programs of the host</param>
    /// <param name="units">The service manager of the host</param>
    /// <param name="options">The settings of the panel</param>
    public HostMusicStorage(HostShell shell, IUnitManager units, IOptions<PanelOptions> options)
    {
        this._shell = shell;
        this._units = units;
        this._options = options.Value;
    }

    #endregion

    #region Public methods

    /// <inheritdoc />
    public async Task MountAsync(MusicMount mount, ShareCredentials? credentials, CancellationToken cancellation)
    {
        if (credentials is not null)
            await this._shell.WriteFileAsync(this.CredentialsFile(mount.Unit), CredentialsText(credentials), "0600", cancellation);
        else if (!mount.Options.Any(option => option.StartsWith("credentials=", StringComparison.Ordinal)))
            await this._shell.RunAsync("rm", ["-f", this.CredentialsFile(mount.Unit)], null, cancellation);
        await this._shell.WriteFileAsync(Path.Combine(this._options.SystemdUnitFolder, mount.Unit), mount.UnitText($"Lux OS music {Path.GetFileName(mount.Where)}"), "0644", cancellation);
        await this._units.ReloadAsync();
        await this._units.EnableAsync(mount.Unit);
        await this._units.RestartAsync(mount.Unit);

        using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        limit.CancelAfter(s_mountWait);
        while (await this._units.StateAsync(mount.Unit) is UnitState state and not UnitState.Active)
        {
            if (state == UnitState.Failed)
                throw new InvalidOperationException($"{mount.What} could not be mounted");
            await Task.Delay(500, limit.Token);
        }
    }

    /// <inheritdoc />
    public async Task CreateArchiveAsync(string name, ArchiveMode mode, IReadOnlyList<Disk> disks, CancellationToken cancellation) =>
        await this._shell.RunAsync("zpool", mode.CreateArguments(name, disks.Select(disk => disk.StablePath).ToList(), Path.Combine(this._options.MusicPath, name)), null, cancellation);

    /// <inheritdoc />
    public async Task<ShareTest> TestShareAsync(NetworkShare share, CancellationToken cancellation)
    {
        string folder = Path.Combine(this._options.DataRoot, "panel", "share-test");
        await this._shell.RunAsync("mkdir", ["-p", folder], null, cancellation);
        string? credentials = null;
        if (share.Credentials is not null)
        {
            credentials = this.CredentialsFile("share-test");
            await this._shell.WriteFileAsync(credentials, CredentialsText(share.Credentials), "0600", cancellation);
        }

        string? error = null;
        try
        {
            foreach (string version in share.Protocol == ShareProtocol.Smb ? s_smbVersions : [string.Empty])
            {
                MusicMount mount = share.Protocol == ShareProtocol.Smb
                    ? MusicMount.ForSmb(share.Server, share.Path, version, credentials, folder)
                    : MusicMount.ForNfs(share.Server, share.Path, folder);
                using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
                limit.CancelAfter(s_testWait);
                try
                {
                    await this._shell.RunAsync("mount", ["-t", mount.Type, "-o", string.Join(',', mount.Options.Where(option => option != "_netdev")), mount.What, folder], null, limit.Token);
                    await this._shell.RunAsync("umount", [folder], null, cancellation);
                    return new ShareTest(true, share.Protocol == ShareProtocol.Smb ? version : null, null);
                }
                catch (HostCommandException failure)
                {
                    // An older dialect the server does not speak says nothing of why a newer one was refused
                    if (error is null || !failure.Error.Contains("error(95)", StringComparison.Ordinal))
                        error = failure.Error;
                }
                catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
                {
                    error = "timeout";
                }
            }
            return new ShareTest(false, null, error);
        }
        finally
        {
            if (credentials is not null)
                await this._shell.RunAsync("rm", ["-f", credentials], null, CancellationToken.None);
        }
    }

    /// <inheritdoc />
    public async Task ShareMusicAsync(ShareCredentials credentials, CancellationToken cancellation)
    {
        await this.ConfigureSambaAsync(credentials.User, cancellation);
        await this._shell.RunAsync("smbpasswd", ["-s", "-a", credentials.User], $"{credentials.Password}\n{credentials.Password}\n", cancellation);
        await this._units.EnableAsync(SambaUnit);
        await this._units.RestartAsync(SambaUnit);
    }

    /// <inheritdoc />
    public async Task ResumeSharingAsync(string user, CancellationToken cancellation)
    {
        await this.ConfigureSambaAsync(user, cancellation);
        await this._units.EnableAsync(SambaUnit);
        await this._units.RestartAsync(SambaUnit);
    }

    /// <inheritdoc />
    public async Task StopSharingAsync(CancellationToken cancellation)
    {
        await this._units.StopAsync(SambaUnit);
        await this._units.DisableAsync(SambaUnit);
    }

    /// <inheritdoc />
    public async Task<ShareCredentials?> CredentialsAsync(string unit, CancellationToken cancellation)
    {
        string text;
        try
        {
            text = await this._shell.RunAsync("cat", [this.CredentialsFile(unit)], null, cancellation);
        }
        catch (HostCommandException)
        {
            return null;
        }
        Dictionary<string, string> values = text.Split('\n')
            .Select(line => line.Split('=', 2))
            .Where(pair => pair.Length == 2)
            .ToDictionary(pair => pair[0], pair => pair[1]);
        return values.TryGetValue("username", out string? user) && values.TryGetValue("password", out string? password) ? new ShareCredentials(user, password) : null;
    }

    /// <inheritdoc />
    public async Task UnmountAsync(string unit, CancellationToken cancellation)
    {
        await this._units.StopAsync(unit);
        await this._units.DisableAsync(unit);
        await this._shell.RunAsync("rm", ["-f", Path.Combine(this._options.SystemdUnitFolder, unit), this.CredentialsFile(unit)], null, cancellation);
        await this._units.ReloadAsync();
    }

    #endregion

    #region Private methods

    /// <summary>
    /// Creates the account of the share, mounts the folder that shows the music to Samba, where it stays from then on,
    /// and writes the configuration of Samba
    /// </summary>
    /// <param name="user">The user of the share</param>
    /// <param name="cancellation">Cancels the configuration</param>
    /// <returns>A task that completes when the configuration is written</returns>
    private async Task ConfigureSambaAsync(string user, CancellationToken cancellation)
    {
        await this._shell.RunAsync("sh", ["-c", ShareUserScript, "sh", user, ShareUserComment], null, cancellation);
        string passwords = Path.Combine(this._options.DataRoot, "samba", "passdb.tdb");
        await this._shell.RunAsync("mkdir", ["-p", Path.GetDirectoryName(passwords)!], null, cancellation);
        MusicMount sharing = MusicMount.ForSharing(this._options.MusicPath, this._options.MusicSharePath);
        if (await this._units.StateAsync(sharing.Unit) != UnitState.Active)
            await this.MountAsync(sharing, null, cancellation);
        await this._shell.WriteFileAsync(this._options.SambaConfig, SambaConfig.Text(user, this._options.MusicSharePath, passwords), "0644", cancellation);
    }

    /// <summary>
    /// The file of the credentials of a mount
    /// </summary>
    /// <param name="name">The name of the mount</param>
    /// <returns>The path on the host</returns>
    private string CredentialsFile(string name) => Path.Combine(this._options.DataRoot, "panel", "credentials", name);

    /// <summary>
    /// The text of a credentials file of <c>mount.cifs</c>
    /// </summary>
    /// <param name="credentials">The user and the password</param>
    /// <returns>The text</returns>
    private static string CredentialsText(ShareCredentials credentials) => $"username={credentials.User}\npassword={credentials.Password}\n";

    #endregion
}
