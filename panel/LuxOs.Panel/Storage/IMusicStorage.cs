namespace LuxOs.Panel.Storage;

/// <summary>
/// Where the music is kept on the host: filesystems and shares mounted at boot, new ZFS archives, and the share of the
/// local music on the home network
/// </summary>
public interface IMusicStorage
{
    #region Methods

    /// <summary>
    /// Mounts a source of music now and at every boot
    /// </summary>
    /// <param name="mount">The mount</param>
    /// <param name="credentials">The user and password of an SMB share</param>
    /// <param name="cancellation">Cancels the mount</param>
    /// <returns>A task that completes when the source is mounted</returns>
    Task MountAsync(MusicMount mount, ShareCredentials? credentials, CancellationToken cancellation);

    /// <summary>
    /// Creates a ZFS archive on some disks, erasing them, mounted in a folder of the music
    /// </summary>
    /// <param name="name">The name of the archive</param>
    /// <param name="mode">How the music spreads over the disks</param>
    /// <param name="disks">The disks</param>
    /// <param name="cancellation">Cancels the creation</param>
    /// <returns>A task that completes when the archive is mounted</returns>
    Task CreateArchiveAsync(string name, ArchiveMode mode, IReadOnlyList<Disk> disks, CancellationToken cancellation);

    /// <summary>
    /// Tries a network share: mounts it for a moment and unmounts it
    /// </summary>
    /// <param name="share">The share</param>
    /// <param name="cancellation">Cancels the test</param>
    /// <returns>The outcome</returns>
    Task<ShareTest> TestShareAsync(NetworkShare share, CancellationToken cancellation);

    /// <summary>
    /// Shares the music on the home network with a user and a password
    /// </summary>
    /// <param name="credentials">The user and the password</param>
    /// <param name="cancellation">Cancels the configuration</param>
    /// <returns>A task that completes when the share is served</returns>
    Task ShareMusicAsync(ShareCredentials credentials, CancellationToken cancellation);

    /// <summary>
    /// Shares the music again for a user whose password Samba keeps already, as after a restore
    /// </summary>
    /// <param name="user">The user</param>
    /// <param name="cancellation">Cancels the configuration</param>
    /// <returns>A task that completes when the share is served</returns>
    Task ResumeSharingAsync(string user, CancellationToken cancellation);

    /// <summary>
    /// Stops sharing the music on the home network
    /// </summary>
    /// <param name="cancellation">Cancels the request</param>
    /// <returns>A task that completes when the share is no longer served</returns>
    Task StopSharingAsync(CancellationToken cancellation);

    /// <summary>
    /// Unmounts a source of music for good: its mount unit and its credentials are deleted
    /// </summary>
    /// <param name="unit">The mount unit</param>
    /// <param name="cancellation">Cancels the request</param>
    /// <returns>A task that completes when the source is gone</returns>
    Task UnmountAsync(string unit, CancellationToken cancellation);

    #endregion
}

/// <summary>
/// A user and a password
/// </summary>
/// <param name="User">The user</param>
/// <param name="Password">The password</param>
public sealed record ShareCredentials(string User, string Password)
{
    #region Public methods

    /// <inheritdoc />
    public override string ToString() => this.User;

    #endregion
}

/// <summary>
/// The protocol of a network share
/// </summary>
public enum ShareProtocol
{
    /// <summary>
    /// SMB, from 3.1.1 down to 2.0
    /// </summary>
    Smb,

    /// <summary>
    /// NFS
    /// </summary>
    Nfs,
}

/// <summary>
/// A share of music on the network
/// </summary>
/// <param name="Protocol">Its protocol</param>
/// <param name="Server">The name or address of its server</param>
/// <param name="Path">The share for SMB, the exported path for NFS</param>
/// <param name="Credentials">The user and password of an SMB share, none for a guest share</param>
public sealed record NetworkShare(ShareProtocol Protocol, string Server, string Path, ShareCredentials? Credentials)
{
    #region Properties

    /// <summary>
    /// The address of the share as a person reads it
    /// </summary>
    public string Address => this.Protocol == ShareProtocol.Smb ? $"//{this.Server}/{this.Path.Trim('/')}" : $"{this.Server}:/{this.Path.TrimStart('/')}";

    #endregion
}

/// <summary>
/// The outcome of the test of a network share
/// </summary>
/// <param name="Reached">Whether the share mounted</param>
/// <param name="Version">The SMB dialect the server answered, for SMB</param>
/// <param name="Error">Why it did not mount</param>
public sealed record ShareTest(bool Reached, string? Version, string? Error);
