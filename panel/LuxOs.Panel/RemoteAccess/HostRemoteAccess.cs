using LuxOs.Panel.Configuration;
using LuxOs.Panel.HostSystem;
using LuxOs.Panel.Player;
using Microsoft.Extensions.Options;

namespace LuxOs.Panel.RemoteAccess;

/// <summary>
/// ddclient and acme.sh of the host: the configuration of ddclient readable by root only, acme.sh with its home, its
/// account and the credentials of the DNS provider in the data of the appliance, and a daily timer of the host that
/// renews the certificate when it is due
/// </summary>
public sealed class HostRemoteAccess : IRemoteHost
{
    #region Constants

    /// <summary>
    /// The unit of ddclient
    /// </summary>
    private const string DdnsUnit = "ddclient.service";

    /// <summary>
    /// The configuration file of ddclient
    /// </summary>
    private const string DdnsConfiguration = "/etc/ddclient.conf";

    /// <summary>
    /// The timer of the renewal
    /// </summary>
    private const string RenewalTimer = "lux-acme.timer";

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
    /// Creates the tools
    /// </summary>
    /// <param name="shell">The programs of the host</param>
    /// <param name="units">The service manager of the host</param>
    /// <param name="options">The settings of the panel</param>
    public HostRemoteAccess(HostShell shell, IUnitManager units, IOptions<PanelOptions> options)
    {
        this._shell = shell;
        this._units = units;
        this._options = options.Value;
    }

    #endregion

    #region Public methods

    /// <inheritdoc />
    public async Task StartDdnsAsync(string configuration, CancellationToken cancellation)
    {
        await this._shell.WriteFileAsync(DdnsConfiguration, configuration, "0600", cancellation);
        await this._units.EnableAsync(DdnsUnit);
        await this._units.RestartAsync(DdnsUnit);
    }

    /// <inheritdoc />
    public async Task StopDdnsAsync(CancellationToken cancellation)
    {
        await this._units.StopAsync(DdnsUnit);
        await this._units.DisableAsync(DdnsUnit);
    }

    /// <inheritdoc />
    public Task<UnitState> DdnsStateAsync() => this._units.StateAsync(DdnsUnit);

    /// <inheritdoc />
    public async Task<IReadOnlyList<AcmeDnsProvider>> DnsProvidersAsync(CancellationToken cancellation) =>
        AcmeDnsProvider.Parse(await this._shell.RunAsync("sh", ["-c", AcmeDnsProvider.ListingScript], null, cancellation));

    /// <inheritdoc />
    public async Task CertifyAsync(CertificateRequest request, CancellationToken cancellation)
    {
        string home = AcmeFolders.Home(this._options.DataRoot);
        await this._shell.RunAsync("mkdir", ["-p", home, request.CertificateFolder], null, cancellation);
        await this._shell.RunAsync("chmod", ["0700", home], null, cancellation);

        string variables = string.Concat(request.DnsVariables.Select(variable => $"{variable.Key}={variable.Value}\n"));
        await this._shell.RunAsync("sh", ["-c", Certificates.RunWithInput, "sh", .. Certificates.IssueArguments(home, request.Domain, request.Challenge, request.DnsHook)], variables, cancellation);
        await this._shell.RunAsync("sh", ["-c", Certificates.RunWithInput, "sh", .. Certificates.InstallArguments(home, request.Domain, request.CertificateFolder)], string.Empty, cancellation);

        foreach ((string name, string text) in AcmeFolders.RenewalUnits(home))
            await this._shell.WriteFileAsync(Path.Combine(this._options.SystemdUnitFolder, name), text, "0644", cancellation);
        await this._units.ReloadAsync();
        await this._units.EnableAsync(RenewalTimer);
        await this._units.RestartAsync(RenewalTimer);
    }

    #endregion
}

/// <summary>
/// The folders of acme.sh in the data of the appliance and the units of its renewal
/// </summary>
public static class AcmeFolders
{
    #region Public methods

    /// <summary>
    /// The home of acme.sh, with its account, its certificates and the credentials of the DNS provider
    /// </summary>
    /// <param name="dataRoot">The data root</param>
    /// <returns>The folder</returns>
    public static string Home(string dataRoot) => Path.Combine(dataRoot, "acme");

    /// <summary>
    /// The service and the daily timer that renew the certificates of acme.sh when due
    /// </summary>
    /// <param name="home">The home of acme.sh</param>
    /// <returns>The units, by file name</returns>
    public static IReadOnlyList<(string Name, string Text)> RenewalUnits(string home) =>
    [
        ("lux-acme.service", $"""
            [Unit]
            Description=Lux OS renewal of the certificate of remote access
            Wants=network-online.target
            After=network-online.target

            [Service]
            Type=oneshot
            ExecStart=/usr/bin/acme.sh --cron --home {home} --config-home {home}

            """),
        ("lux-acme.timer", """
            [Unit]
            Description=Lux OS daily renewal of the certificate of remote access

            [Timer]
            OnCalendar=*-*-* 05:00
            RandomizedDelaySec=1h
            Persistent=true

            [Install]
            WantedBy=timers.target

            """),
    ];

    #endregion
}
