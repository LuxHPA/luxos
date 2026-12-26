using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace LuxOs.Panel.Releases;

/// <summary>
/// The published releases of the repositories of Lux High Precision Audio on GitHub, read anonymously: a repository not
/// yet public has none
/// </summary>
public sealed class GitHubReleases
{
    #region Constants

    /// <summary>
    /// The organization of the repositories
    /// </summary>
    private const string Organization = "LuxHPA";

    #endregion

    #region Fields

    /// <summary>
    /// The client of the GitHub API
    /// </summary>
    private readonly HttpClient _http;

    #endregion

    #region Constructor

    /// <summary>
    /// Creates the reader
    /// </summary>
    /// <param name="http">A client whose base address is the GitHub API</param>
    public GitHubReleases(HttpClient http)
    {
        this._http = http;
    }

    #endregion

    #region Public methods

    /// <summary>
    /// The published releases of a repository, the most recent first
    /// </summary>
    /// <param name="repository">The repository, as <c>luxplayer</c></param>
    /// <param name="cancellation">Cancels the request</param>
    /// <returns>The releases whose tag is a release version</returns>
    public async Task<IReadOnlyList<GitHubRelease>> ListAsync(string repository, CancellationToken cancellation)
    {
        using HttpResponseMessage response = await this._http.GetAsync($"repos/{Organization}/{repository}/releases?per_page=30", cancellation);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return [];

        response.EnsureSuccessStatusCode();
        ReleaseDocument[] releases = await response.Content.ReadFromJsonAsync<ReleaseDocument[]>(cancellation) ?? [];
        List<GitHubRelease> published = [];
        foreach (ReleaseDocument release in releases)
        {
            if (release.Draft || release.Prerelease || !SemanticVersion.TryParse(release.TagName, out SemanticVersion version))
                continue;

            published.Add(new GitHubRelease(
                version,
                release.Assets.ToDictionary(asset => asset.Name, asset => new Uri(asset.BrowserDownloadUrl), StringComparer.Ordinal)));
        }
        return published;
    }

    #endregion

    #region Nested types

    /// <summary>
    /// A release as the API describes it
    /// </summary>
    private sealed record ReleaseDocument(
        [property: JsonPropertyName("tag_name")] string TagName,
        [property: JsonPropertyName("draft")] bool Draft,
        [property: JsonPropertyName("prerelease")] bool Prerelease,
        [property: JsonPropertyName("assets")] AssetDocument[] Assets);

    /// <summary>
    /// A file of a release as the API describes it
    /// </summary>
    private sealed record AssetDocument(
        [property: JsonPropertyName("name")] string Name,
        [property: JsonPropertyName("browser_download_url")] string BrowserDownloadUrl);

    #endregion
}

/// <summary>
/// A published release
/// </summary>
/// <param name="Version">Its version</param>
/// <param name="Assets">Its files, by name</param>
public sealed record GitHubRelease(SemanticVersion Version, IReadOnlyDictionary<string, Uri> Assets);
