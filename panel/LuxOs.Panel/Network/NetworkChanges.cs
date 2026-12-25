using System.Net;

namespace LuxOs.Panel.Network;

/// <summary>
/// The changes of the network, one at a time: a change goes on when the page that asked for it loses the appliance, as it
/// does when the address it used changes
/// </summary>
/// <param name="network">The network of the host</param>
public sealed class NetworkChanges(INetworkSettings network)
{
    #region Fields

    /// <summary>
    /// 1 while a change runs
    /// </summary>
    private int _running;

    #endregion

    #region Public methods

    /// <summary>
    /// Gives an interface new settings
    /// </summary>
    /// <param name="change">The settings</param>
    /// <returns>A task that completes when the interface is connected with them</returns>
    public Task ApplyAsync(NetworkChange change) => this.RunAsync(async () =>
    {
        IReadOnlyList<HostInterface> before = await network.InterfacesAsync(CancellationToken.None);
        IPAddress address = await network.ApplyAsync(change, CancellationToken.None);
        return before.Any(entry => entry.Addresses.Any(own => own.Address.Equals(address))) ? null : address;
    });

    /// <summary>
    /// Disconnects a Wi-Fi interface and forgets its network
    /// </summary>
    /// <param name="interfaceName">The Wi-Fi interface</param>
    /// <returns>A task that completes when the interface is off</returns>
    public Task ForgetWifiAsync(string interfaceName) => this.RunAsync(async () =>
    {
        await network.ForgetWifiAsync(interfaceName);
        return null;
    });

    #endregion

    #region Private methods

    /// <summary>
    /// Runs a change, unless one runs
    /// </summary>
    /// <param name="change">The change, which gives the new address of the appliance</param>
    /// <returns>A task that completes when the change ended</returns>
    /// <exception cref="InvalidOperationException">A change runs</exception>
    private async Task RunAsync(Func<Task<IPAddress?>> change)
    {
        if (Interlocked.Exchange(ref this._running, 1) == 1)
            throw new InvalidOperationException("another change of the network is running");
        this.Changed?.Invoke();
        try
        {
            this.NewAddress = await Task.Run(change);
        }
        finally
        {
            this._running = 0;
            this.Changed?.Invoke();
        }
    }

    #endregion

    #region Properties

    /// <summary>
    /// Whether a change runs
    /// </summary>
    public bool Running => this._running == 1;

    /// <summary>
    /// The address the last change gave the appliance, or <see langword="null"/> when it had it already
    /// </summary>
    public IPAddress? NewAddress { get; private set; }

    #endregion

    #region Events

    /// <summary>
    /// Raised when a change starts and when it ends
    /// </summary>
    public event Action? Changed;

    #endregion
}
