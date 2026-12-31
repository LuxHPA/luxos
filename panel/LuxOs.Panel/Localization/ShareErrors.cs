using Microsoft.Extensions.Localization;

namespace LuxOs.Panel.Localization;

/// <summary>
/// Why a network share did not mount, in the language of the page: mount.cifs and mount.nfs answer in English with the
/// code of the system error, which tells a person nothing
/// </summary>
public static class ShareErrors
{
    #region Static fields

    /// <summary>
    /// The texts of the errors, by what the mount commands write for them
    /// </summary>
    private static readonly (string[] Marks, string Key)[] s_errors =
    [
        (["error(13)", "access denied", "Permission denied"], "denied"),
        (["error(2)", "No such file or directory"], "notFound"),
        (["error(101)", "error(111)", "error(112)", "error(113)", "error(115)", "timeout", "timed out", "No route to host", "resolve"], "unreachable"),
    ];

    #endregion

    #region Public methods

    /// <summary>
    /// The reason a share did not mount
    /// </summary>
    /// <param name="texts">The texts of the interface</param>
    /// <param name="error">What the mount command wrote</param>
    /// <returns>The reason in the language of the page, or what the command wrote when it is none of the known ones</returns>
    public static string ShareError(this IStringLocalizer<Strings> texts, string error)
    {
        foreach ((string[] marks, string key) in s_errors)
        {
            if (marks.Any(mark => error.Contains(mark, StringComparison.OrdinalIgnoreCase)))
                return texts[$"setup.music.errors.{key}"];
        }
        return error;
    }

    #endregion
}
