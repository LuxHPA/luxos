using LuxOs.Panel.Support;

namespace LuxOs.Panel.Development;

/// <summary>
/// The SSH access of a development run on a system that is not the appliance: the panel shows it as unavailable
/// </summary>
internal sealed class UnavailableSupportAccess : ISupportAccess
{
    #region Public methods

    /// <inheritdoc />
    public Task<SupportAccessState> StateAsync(CancellationToken cancellation) => Task.FromResult(SupportAccessState.Unavailable);

    /// <inheritdoc />
    public Task EnableWithKeyAsync(string publicKey, CancellationToken cancellation) => throw new NotSupportedException("no SSH access on this system");

    /// <inheritdoc />
    public Task EnableWithPasswordAsync(string password, CancellationToken cancellation) => throw new NotSupportedException("no SSH access on this system");

    /// <inheritdoc />
    public Task DisableAsync(CancellationToken cancellation) => throw new NotSupportedException("no SSH access on this system");

    #endregion
}
