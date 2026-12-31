namespace LuxOs.Panel.Storage;

/// <summary>
/// A network share as it is typed
/// </summary>
/// <param name="Protocol">Its protocol</param>
/// <param name="Server">The name or address of its server</param>
/// <param name="Path">The share for SMB, the exported path for NFS</param>
/// <param name="User">The user of an SMB share, none for a guest share</param>
/// <param name="Password">The password of an SMB share</param>
public sealed record ShareFields(
    ShareProtocol Protocol = ShareProtocol.Smb,
    string? Server = null,
    string? Path = null,
    string? User = null,
    string? Password = null)
{
    #region Properties

    /// <summary>
    /// The share
    /// </summary>
    public NetworkShare Share => new NetworkShare(
        this.Protocol,
        this.Server?.Trim() ?? string.Empty,
        this.Path?.Trim() ?? string.Empty,
        this.Protocol == ShareProtocol.Smb && !string.IsNullOrWhiteSpace(this.User)
            ? new ShareCredentials(this.User.Trim(), this.Password ?? string.Empty)
            : null);

    /// <summary>
    /// Whether the share has a server and a path
    /// </summary>
    public bool Complete => !string.IsNullOrWhiteSpace(this.Server) && !string.IsNullOrWhiteSpace(this.Path);

    #endregion
}
