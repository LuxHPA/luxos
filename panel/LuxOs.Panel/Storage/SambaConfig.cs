namespace LuxOs.Panel.Storage;

/// <summary>
/// The configuration of Samba that shares the music on the home network: one share with a folder for each source, read
/// and written by one user with a password, from the private address ranges only, SMB 2 and later; the passwords are
/// kept with the data of the appliance. The share is refused while its folder is not mounted, since a write would then
/// end in the memory of the host
/// </summary>
public static class SambaConfig
{
    #region Constants

    /// <summary>
    /// The name of the share
    /// </summary>
    public const string ShareName = "Music";

    #endregion

    #region Public methods

    /// <summary>
    /// The text of <c>smb.conf</c>
    /// </summary>
    /// <param name="user">The user of the share</param>
    /// <param name="sharePath">The folder where the host shows the music to Samba</param>
    /// <param name="passwords">The file of the passwords of Samba</param>
    /// <returns>The text</returns>
    public static string Text(string user, string sharePath, string passwords) => $"""
        [global]
           server string = Lux OS
           server role = standalone server
           server min protocol = SMB2_02
           disable netbios = yes
           smb ports = 445
           map to guest = never
           restrict anonymous = 2
           hosts allow = 127.0.0.1 10.0.0.0/255.0.0.0 172.16.0.0/255.240.0.0 192.168.0.0/255.255.0.0 169.254.0.0/255.255.0.0 ::1 fe80::/10 fc00::/7
           hosts deny = ALL
           passdb backend = tdbsam:{passwords}
           load printers = no
           printcap name = /dev/null
           disable spoolss = yes
           log level = 1

        [{ShareName}]
           path = {sharePath}
           root preexec = mountpoint -q {sharePath}
           root preexec close = yes
           valid users = {user}
           read only = no
           force user = root
           browseable = yes

        """;

    /// <summary>
    /// Whether a name can be the user of the share: a lower-case letter or an underscore, then up to 31 lower-case
    /// letters, digits, dashes and underscores
    /// </summary>
    /// <param name="user">The name</param>
    /// <returns>Whether it can</returns>
    public static bool ValidUser(string? user) =>
        user is { Length: >= 1 and <= 32 }
        && (char.IsAsciiLetterLower(user[0]) || user[0] == '_')
        && user.All(character => char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character) || character is '-' or '_');

    #endregion
}
