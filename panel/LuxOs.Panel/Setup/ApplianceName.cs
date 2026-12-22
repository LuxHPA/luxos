using System.Globalization;
using System.Text;

namespace LuxOs.Panel.Setup;

/// <summary>
/// The name of an appliance as its host name: the name given, in lower case without accents, its other characters as
/// dashes, after <c>lux-</c>; the appliance is reached on the home network as <c>lux-&lt;name&gt;.local</c>
/// </summary>
public static class ApplianceName
{
    #region Constants

    /// <summary>
    /// What every host name starts with
    /// </summary>
    public const string Prefix = "lux-";

    /// <summary>
    /// The longest label of a host name
    /// </summary>
    private const int MaximumLength = 63;

    #endregion

    #region Public methods

    /// <summary>
    /// The host name of a name given by a person
    /// </summary>
    /// <param name="name">The name, as <c>Living room</c></param>
    /// <returns>The host name, as <c>lux-living-room</c>, or <see langword="null"/> when nothing of the name is left</returns>
    public static string? HostName(string? name)
    {
        StringBuilder label = new StringBuilder();
        foreach (char character in (name ?? string.Empty).Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark)
                continue;
            char lower = char.ToLowerInvariant(character);
            if (char.IsAsciiLetterLower(lower) || char.IsAsciiDigit(lower))
                label.Append(lower);
            else if (label.Length > 0 && label[^1] != '-')
                label.Append('-');
        }
        string trimmed = label.ToString().Trim('-');
        if (trimmed.StartsWith(Prefix, StringComparison.Ordinal))
            trimmed = trimmed[Prefix.Length..];
        if (trimmed.Length == 0)
            return null;

        string hostName = Prefix + trimmed;
        return hostName.Length <= MaximumLength ? hostName : hostName[..MaximumLength].TrimEnd('-');
    }

    #endregion
}
