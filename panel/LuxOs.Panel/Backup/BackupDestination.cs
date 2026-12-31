using System.Text.Json.Serialization;
using LuxOs.Panel.Storage;

namespace LuxOs.Panel.Backup;

/// <summary>
/// Where the backups go: a network share, a USB disk by the identifier of its filesystem, or a dataset of a ZFS archive
/// </summary>
/// <param name="Kind">What the destination is</param>
/// <param name="Protocol">The protocol of a share</param>
/// <param name="Server">The server of a share</param>
/// <param name="SharePath">The share or exported path of a share</param>
/// <param name="User">The user of an SMB share, none for a guest share</param>
/// <param name="Password">The password of an SMB share</param>
/// <param name="VolumeUuid">The identifier of the filesystem of a USB disk</param>
/// <param name="ArchiveName">The ZFS archive</param>
/// <param name="VolumeLabel">The label of the filesystem of a USB disk, which names it</param>
public sealed record BackupDestination(
    BackupDestinationKind Kind,
    ShareProtocol? Protocol = null,
    string? Server = null,
    string? SharePath = null,
    string? User = null,
    string? Password = null,
    string? VolumeUuid = null,
    string? ArchiveName = null,
    string? VolumeLabel = null)
{
    #region Constants

    /// <summary>
    /// The folder of the backups on a share or a USB disk, and the dataset of the backups in a ZFS archive
    /// </summary>
    public const string Folder = "lux-backups";

    #endregion

    #region Public methods

    /// <inheritdoc />
    public override string ToString() => this.Kind switch
    {
        BackupDestinationKind.Share => this.Share.Address,
        BackupDestinationKind.Usb => $"USB {this.VolumeLabel ?? this.VolumeUuid}",
        _ => $"{this.ArchiveName}/{Folder}",
    };

    #endregion

    #region Properties

    /// <summary>
    /// The share of a share destination, with its credentials
    /// </summary>
    public NetworkShare Share => this.Fields.Share;

    /// <summary>
    /// The fields of a share destination
    /// </summary>
    [JsonIgnore]
    public ShareFields Fields =>
        new ShareFields(this.Protocol ?? ShareProtocol.Smb, this.Server, this.SharePath, this.User, this.Password);

    /// <summary>
    /// Whether the destination has what it needs
    /// </summary>
    public bool Complete => this.Kind switch
    {
        BackupDestinationKind.Share => this.Fields.Complete,
        BackupDestinationKind.Usb => !string.IsNullOrEmpty(this.VolumeUuid),
        _ => !string.IsNullOrEmpty(this.ArchiveName),
    };

    #endregion
}

/// <summary>
/// What a destination of the backups is
/// </summary>
public enum BackupDestinationKind
{
    /// <summary>
    /// A share on the network
    /// </summary>
    Share,

    /// <summary>
    /// A USB disk
    /// </summary>
    Usb,

    /// <summary>
    /// A dataset of a ZFS archive of the appliance
    /// </summary>
    Archive,
}

/// <summary>
/// The places the backups can be kept, opened one at a time
/// </summary>
public interface IBackupStorage
{
    #region Methods

    /// <summary>
    /// Opens a destination: mounts it and finds its folder of the backups, creating it
    /// </summary>
    /// <param name="destination">The destination</param>
    /// <param name="cancellation">Cancels the opening</param>
    /// <returns>The folder, which unmounts the destination when disposed</returns>
    /// <exception cref="DestinationNotWritableException">The folder is not there and cannot be created</exception>
    Task<IBackupFolder> OpenAsync(BackupDestination destination, CancellationToken cancellation);

    #endregion
}

/// <summary>
/// A destination that is there and takes no file
/// </summary>
/// <param name="cause">What the write failed with</param>
public sealed class DestinationNotWritableException(Exception cause) : Exception(cause.Message, cause);

/// <summary>
/// The folder of the backups at an open destination
/// </summary>
public interface IBackupFolder : IAsyncDisposable
{
    #region Methods

    /// <summary>
    /// The backups in the folder
    /// </summary>
    /// <param name="cancellation">Cancels the reading</param>
    /// <returns>The backups, the newest first</returns>
    Task<IReadOnlyList<BackupFile>> ListAsync(CancellationToken cancellation);

    /// <summary>
    /// Opens a file of the folder for reading
    /// </summary>
    /// <param name="fileName">The name of the file</param>
    /// <returns>Its content</returns>
    Stream OpenRead(string fileName);

    /// <summary>
    /// Creates or replaces a file of the folder
    /// </summary>
    /// <param name="fileName">The name of the file</param>
    /// <returns>Its content, written when closed</returns>
    Stream OpenWrite(string fileName);

    /// <summary>
    /// Renames a file of the folder, replacing one with the new name
    /// </summary>
    /// <param name="fileName">The name of the file</param>
    /// <param name="newName">Its new name</param>
    /// <param name="cancellation">Cancels the request</param>
    /// <returns>A task that completes when the file has its new name</returns>
    Task RenameAsync(string fileName, string newName, CancellationToken cancellation);

    /// <summary>
    /// Deletes a file of the folder
    /// </summary>
    /// <param name="fileName">The name of the file</param>
    /// <param name="cancellation">Cancels the request</param>
    /// <returns>A task that completes when the file is gone</returns>
    Task DeleteAsync(string fileName, CancellationToken cancellation);

    #endregion
}
