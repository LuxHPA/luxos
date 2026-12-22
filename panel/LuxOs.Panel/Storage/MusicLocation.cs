namespace LuxOs.Panel.Storage;

/// <summary>
/// A source of the music of the appliance, as its configuration keeps it: what it is and where it is mounted, so that
/// the panel lists it, removes it, and finds it again on other hardware after a restore. The password of a share is not
/// here: it stays in the credentials file of its mount
/// </summary>
/// <param name="Kind">What the source is</param>
/// <param name="Key">What identifies it: the identifier of a filesystem, the name of an archive, the address of a share</param>
/// <param name="Where">The folder of the music it is mounted in</param>
/// <param name="Label">The name a person knows it by: the label of a filesystem, none for the others</param>
/// <param name="Protocol">The protocol of a share</param>
/// <param name="Server">The server of a share</param>
/// <param name="SharePath">The share or exported path of a share</param>
/// <param name="User">The user of an SMB share, none for a guest share</param>
/// <param name="SmbVersion">The SMB dialect the server of an SMB share answered</param>
public sealed record MusicLocation(
    MusicLocationKind Kind,
    string Key,
    string Where,
    string? Label = null,
    ShareProtocol? Protocol = null,
    string? Server = null,
    string? SharePath = null,
    string? User = null,
    string? SmbVersion = null)
{
    #region Properties

    /// <summary>
    /// The mount unit of a filesystem or a share
    /// </summary>
    public string Unit => MusicMount.UnitName(this.Where);

    #endregion
}

/// <summary>
/// What a source of music is
/// </summary>
public enum MusicLocationKind
{
    /// <summary>
    /// The music folder of the system disk
    /// </summary>
    SystemFolder,

    /// <summary>
    /// A filesystem of a disk used as it is
    /// </summary>
    Volume,

    /// <summary>
    /// A ZFS archive
    /// </summary>
    Archive,

    /// <summary>
    /// A share on the network
    /// </summary>
    Share,
}
