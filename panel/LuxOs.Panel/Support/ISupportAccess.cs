namespace LuxOs.Panel.Support;

/// <summary>
/// The SSH access for assistance: off by default, turned on from the panel with a public key or a password set at that
/// moment, reachable from private networks only, turned off from the panel
/// </summary>
public interface ISupportAccess
{
    #region Constants

    /// <summary>
    /// The user of the access, the only one SSH lets in
    /// </summary>
    public const string User = "lux";

    #endregion

    #region Methods

    /// <summary>
    /// The state of the access
    /// </summary>
    /// <param name="cancellation">Cancels the reading</param>
    /// <returns>The state</returns>
    Task<SupportAccessState> StateAsync(CancellationToken cancellation);

    /// <summary>
    /// Turns the access on with a public key
    /// </summary>
    /// <param name="publicKey">The public key, in the format of <c>authorized_keys</c></param>
    /// <param name="cancellation">Cancels the request</param>
    /// <returns>A task that completes when the access is on</returns>
    Task EnableWithKeyAsync(string publicKey, CancellationToken cancellation);

    /// <summary>
    /// Turns the access on with a password
    /// </summary>
    /// <param name="password">The password</param>
    /// <param name="cancellation">Cancels the request</param>
    /// <returns>A task that completes when the access is on</returns>
    Task EnableWithPasswordAsync(string password, CancellationToken cancellation);

    /// <summary>
    /// Turns the access off and forgets its key or password
    /// </summary>
    /// <param name="cancellation">Cancels the request</param>
    /// <returns>A task that completes when the access is off</returns>
    Task DisableAsync(CancellationToken cancellation);

    #endregion
}

/// <summary>
/// The state of the SSH access
/// </summary>
public enum SupportAccessState
{
    /// <summary>
    /// The system has no SSH access the panel controls
    /// </summary>
    Unavailable,

    /// <summary>
    /// The access is off
    /// </summary>
    Off,

    /// <summary>
    /// The access is on with a public key
    /// </summary>
    OnWithKey,

    /// <summary>
    /// The access is on with a password
    /// </summary>
    OnWithPassword,
}
