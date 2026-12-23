using System.Text.Json;

namespace LuxOs.Panel.SystemImage;

/// <summary>
/// What a RAUC bundle declares in its signed manifest: the system it is for and the version it installs
/// </summary>
/// <param name="Compatible">The compatible string of the system it is for, as <c>luxos-x86-64</c></param>
/// <param name="Version">The version it installs, as the manifest writes it</param>
public sealed record BundleInfo(string Compatible, string Version)
{
    #region Public methods

    /// <summary>
    /// Reads the output of <c>rauc info --output-format=json</c>, whose <c>compatible</c> and <c>version</c> come from
    /// the manifest of the bundle
    /// </summary>
    /// <param name="json">The output</param>
    /// <returns>The bundle</returns>
    /// <exception cref="JsonException">The output is not the information of a bundle</exception>
    public static BundleInfo Parse(string json)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        JsonElement root = document.RootElement;
        string compatible = root.GetProperty("compatible").GetString() ?? throw new JsonException("the bundle names no compatible string");
        string version = root.TryGetProperty("version", out JsonElement versionElement) ? versionElement.GetString() ?? string.Empty : string.Empty;
        return new BundleInfo(compatible, version);
    }

    #endregion
}
