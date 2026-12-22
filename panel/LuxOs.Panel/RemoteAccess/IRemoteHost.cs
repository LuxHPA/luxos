using LuxOs.Panel.Player;

namespace LuxOs.Panel.RemoteAccess;

/// <summary>
/// The tools of the host that give the appliance its public name: ddclient, which keeps the name pointed at the public
/// address, and acme.sh, which gets and renews its certificate
/// </summary>
public interface IRemoteHost
{
    #region Methods

    /// <summary>
    /// Writes the configuration of ddclient and starts it now and at every boot
    /// </summary>
    /// <param name="configuration">The text of <c>ddclient.conf</c></param>
    /// <param name="cancellation">Cancels the request</param>
    /// <returns>A task that completes when ddclient runs</returns>
    Task StartDdnsAsync(string configuration, CancellationToken cancellation);

    /// <summary>
    /// Stops ddclient now and at boot
    /// </summary>
    /// <param name="cancellation">Cancels the request</param>
    /// <returns>A task that completes when ddclient no longer runs</returns>
    Task StopDdnsAsync(CancellationToken cancellation);

    /// <summary>
    /// The state of ddclient
    /// </summary>
    /// <returns>The state</returns>
    Task<UnitState> DdnsStateAsync();

    /// <summary>
    /// The DNS providers whose API acme.sh uses for the DNS challenge
    /// </summary>
    /// <param name="cancellation">Cancels the reading</param>
    /// <returns>The providers, in the order of their names</returns>
    Task<IReadOnlyList<AcmeDnsProvider>> DnsProvidersAsync(CancellationToken cancellation);

    /// <summary>
    /// Gets the certificate of a name, or keeps the one still valid, installs it where Caddy reads it and renews it every
    /// day it is due
    /// </summary>
    /// <param name="request">The name, the challenge and what the challenge needs</param>
    /// <param name="cancellation">Cancels the request</param>
    /// <returns>A task that completes when the certificate is installed</returns>
    Task CertifyAsync(CertificateRequest request, CancellationToken cancellation);

    #endregion
}

/// <summary>
/// What getting a certificate takes
/// </summary>
/// <param name="Domain">The public name</param>
/// <param name="Challenge">The challenge</param>
/// <param name="DnsHook">The DNS hook of acme.sh, for the DNS challenge</param>
/// <param name="DnsVariables">The variables of the API of the DNS provider, for the DNS challenge</param>
/// <param name="CertificateFolder">The folder of the host where Caddy reads the certificate</param>
public sealed record CertificateRequest(string Domain, AcmeChallenge Challenge, string? DnsHook, IReadOnlyDictionary<string, string> DnsVariables, string CertificateFolder)
{
    #region Public methods

    /// <inheritdoc />
    public override string ToString() => $"{this.Domain} ({this.Challenge})";

    #endregion
}
