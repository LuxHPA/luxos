using LuxOs.Panel.Releases;

namespace LuxOs.Panel.SystemImage;

/// <summary>
/// The <c>/etc/os-release</c> file of the host: one <c>KEY=value</c> per line, the value bare or in quotes. Lux OS
/// writes its version in <c>IMAGE_VERSION</c>
/// </summary>
public static class OsRelease
{
    #region Constants

    /// <summary>
    /// The path of the file on the host
    /// </summary>
    internal const string HostFile = "/etc/os-release";

    /// <summary>
    /// The field of the version of the image
    /// </summary>
    private const string ImageVersionField = "IMAGE_VERSION";

    #endregion

    #region Public methods

    /// <summary>
    /// The version of the system image
    /// </summary>
    /// <param name="text">The content of the file</param>
    /// <returns>The version, or <see langword="null"/> when the file has no release version in <c>IMAGE_VERSION</c></returns>
    public static SemanticVersion? ImageVersion(string text) =>
        SemanticVersion.TryParse(Field(text, ImageVersionField), out SemanticVersion version) ? version : null;

    /// <summary>
    /// A field of the file, without its quotes
    /// </summary>
    /// <param name="text">The content of the file</param>
    /// <param name="key">The field, as <c>IMAGE_VERSION</c></param>
    /// <returns>The value, or <see langword="null"/> when the file lacks the field</returns>
    internal static string? Field(string text, string key)
    {
        foreach (string raw in text.Split('\n'))
        {
            string line = raw.Trim();
            int equals = line.IndexOf('=');
            if (equals <= 0 || line.StartsWith('#') || line[..equals] != key)
                continue;

            string value = line[(equals + 1)..];
            if (value.Length >= 2 && (value[0] == '"' || value[0] == '\'') && value[^1] == value[0])
                value = value[1..^1];
            return value;
        }
        return null;
    }

    #endregion
}
