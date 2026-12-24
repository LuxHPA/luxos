using System.Text;

namespace LuxOs.Panel.Storage;

/// <summary>
/// A source of music mounted at boot in a folder of the music, as a systemd mount unit: a disk or a share that is not
/// there never holds the boot, since the mount is wanted and not required, and is not waited for by the filesystems of
/// the host; its mount gives up after a time
/// </summary>
/// <param name="What">The device or the share</param>
/// <param name="Where">The folder it is mounted in</param>
/// <param name="Type">The type of filesystem</param>
/// <param name="Options">The options of the mount, without <c>nofail</c></param>
/// <param name="Network">Whether it comes from the network</param>
public sealed record MusicMount(string What, string Where, string Type, IReadOnlyList<string> Options, bool Network)
{
    #region Constants

    /// <summary>
    /// The seconds the mount has to complete
    /// </summary>
    private const int TimeoutSeconds = 30;

    #endregion

    #region Public methods

    /// <summary>
    /// The mount of a filesystem used as it is, found by its identifier
    /// </summary>
    /// <param name="volume">The filesystem</param>
    /// <param name="where">The folder it is mounted in</param>
    /// <returns>The mount</returns>
    public static MusicMount ForVolume(Volume volume, string where) =>
        new MusicMount($"/dev/disk/by-uuid/{volume.Uuid}", where, volume.MountType, ["noatime"], false);

    /// <summary>
    /// The read-only mount of an SMB share
    /// </summary>
    /// <param name="server">The server</param>
    /// <param name="share">The share, a path under the server</param>
    /// <param name="version">The SMB dialect the server answered, as <c>3.1.1</c></param>
    /// <param name="credentials">The file of the user and password, readable by root only; none for a guest share</param>
    /// <param name="where">The folder it is mounted in</param>
    /// <returns>The mount</returns>
    public static MusicMount ForSmb(string server, string share, string version, string? credentials, string where) =>
        new MusicMount($"//{server}/{share.Trim('/')}", where, "cifs", ["ro", $"vers={version}", credentials is null ? "guest" : $"credentials={credentials}", "iocharset=utf8", "_netdev"], true);

    /// <summary>
    /// The read-only mount of an NFS export, which gives up on a server that does not answer
    /// </summary>
    /// <param name="server">The server</param>
    /// <param name="export">The exported path</param>
    /// <param name="where">The folder it is mounted in</param>
    /// <returns>The mount</returns>
    public static MusicMount ForNfs(string server, string export, string where) =>
        new MusicMount($"{server}:/{export.TrimStart('/')}", where, "nfs", ["ro", "soft", "timeo=100", "retrans=2", "_netdev"], true);

    /// <summary>
    /// The mount of a folder of the system disk on itself, which makes a source of it like those of the other disks
    /// </summary>
    /// <param name="where">The folder</param>
    /// <returns>The mount</returns>
    public static MusicMount ForSystemFolder(string where) => new MusicMount(where, where, "none", ["bind"], false);

    /// <summary>
    /// The mount that shows the music to Samba. Read only is the folder of the music itself, on the system disk: the
    /// sources mounted in it, now or later, keep their own access, and the folder of a source that is not mounted
    /// refuses the writes
    /// </summary>
    /// <param name="musicPath">The folder of the music</param>
    /// <param name="where">The folder it is shown in</param>
    /// <returns>The mount</returns>
    public static MusicMount ForSharing(string musicPath, string where) => new MusicMount(musicPath, where, "none", ["rbind", "ro", "rslave"], false);

    /// <summary>
    /// The text of the mount unit
    /// </summary>
    /// <param name="description">The description of the unit</param>
    /// <returns>The text</returns>
    public string UnitText(string description)
    {
        StringBuilder text = new StringBuilder();
        text.Append("[Unit]\n");
        text.Append($"Description={description}\n\n");
        text.Append("[Mount]\n");
        text.Append($"What={this.What}\n");
        text.Append($"Where={this.Where}\n");
        text.Append($"Type={this.Type}\n");
        text.Append($"Options={string.Join(',', ["nofail", .. this.Options])}\n");
        text.Append($"TimeoutSec={TimeoutSeconds}\n\n");
        text.Append("[Install]\n");
        text.Append($"WantedBy={(this.Network ? "remote-fs.target" : "local-fs.target")}\n");
        return text.ToString();
    }

    /// <summary>
    /// The name of the mount unit of a folder, as <c>systemd-escape --path --suffix=mount</c> writes it
    /// </summary>
    /// <param name="where">The folder, an absolute path</param>
    /// <returns>The name</returns>
    public static string UnitName(string where)
    {
        string[] parts = where.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
            return "-.mount";

        StringBuilder name = new StringBuilder();
        string path = string.Join('/', parts);
        for (int index = 0; index < path.Length; index++)
        {
            char character = path[index];
            if (character == '/')
                name.Append('-');
            else if (char.IsAsciiLetterOrDigit(character) || character is ':' or '_' || (character == '.' && index > 0))
                name.Append(character);
            else
            {
                foreach (byte value in Encoding.UTF8.GetBytes(character.ToString()))
                    name.Append($"\\x{value:x2}");
            }
        }
        return name.Append(".mount").ToString();
    }

    /// <summary>
    /// A name of a folder of the music from a name given by a person or a disk: letters, digits, dots, dashes and
    /// underscores, the rest as dashes
    /// </summary>
    /// <param name="name">The name</param>
    /// <param name="fallback">The folder when nothing of the name is left</param>
    /// <returns>The folder name</returns>
    public static string FolderName(string? name, string fallback)
    {
        StringBuilder folder = new StringBuilder();
        foreach (char character in (name ?? string.Empty).Trim())
            folder.Append(char.IsAsciiLetterOrDigit(character) || character is '.' or '_' or '-' ? character : '-');
        string trimmed = folder.ToString().Trim('-', '.');
        return trimmed.Length > 0 ? trimmed : fallback;
    }

    #endregion

    #region Properties

    /// <summary>
    /// The name of the mount unit
    /// </summary>
    public string Unit => UnitName(this.Where);

    #endregion
}
