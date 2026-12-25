using LuxOs.Panel.HostSystem;
using LuxOs.Panel.Releases;

namespace LuxOs.Panel.SystemImage;

/// <summary>
/// Lux OS on the host: its version from <c>/etc/os-release</c>, its slots, the bundles and their installations through
/// the RAUC client of the host, which drives the RAUC service, and the restart through systemd
/// </summary>
public sealed class RaucSystemImage : ISystemImage
{
    #region Constants

    /// <summary>
    /// The release file of the host
    /// </summary>
    private const string OsReleaseFile = "/etc/os-release";

    #endregion

    #region Fields

    /// <summary>
    /// The programs of the host
    /// </summary>
    private readonly HostShell _shell;

    #endregion

    #region Constructor

    /// <summary>
    /// Creates the system image
    /// </summary>
    /// <param name="shell">The programs of the host</param>
    public RaucSystemImage(HostShell shell)
    {
        this._shell = shell;
    }

    #endregion

    #region Public methods

    /// <inheritdoc />
    public async Task<SemanticVersion?> InstalledVersionAsync(CancellationToken cancellation) =>
        OsRelease.ImageVersion(await this._shell.RunAsync("cat", [OsReleaseFile], null, cancellation));

    /// <inheritdoc />
    public async Task<SlotOverview> SlotsAsync(CancellationToken cancellation) =>
        SlotOverview.Parse(await this._shell.RunAsync("rauc", ["status", "--output-format=json"], null, cancellation));

    /// <inheritdoc />
    public async Task<BundleInfo> InspectAsync(string bundle, CancellationToken cancellation) =>
        BundleInfo.Parse(await this._shell.RunAsync("rauc", ["info", "--output-format=json", bundle], null, cancellation));

    /// <inheritdoc />
    public async Task InstallAsync(string bundle, Action<int> progress, CancellationToken cancellation)
    {
        string? cause = null;
        try
        {
            await this._shell.RunLinesAsync("rauc", ["install", bundle], line =>
            {
                if (RaucInstallOutput.TryProgress(line, out int percent))
                    progress(percent);
                cause = RaucInstallOutput.Error(line) ?? cause;
            }, cancellation);
        }
        catch (HostCommandException error) when (cause is not null)
        {
            throw new InvalidOperationException(cause, error);
        }
    }

    /// <inheritdoc />
    public Task RebootAsync(CancellationToken cancellation) => this._shell.RunAsync("systemctl", ["reboot"], null, cancellation);

    /// <inheritdoc />
    public Task ShutDownAsync(CancellationToken cancellation) => this._shell.RunAsync("systemctl", ["poweroff"], null, cancellation);

    #endregion
}
