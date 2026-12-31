using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace LuxOs.Panel.Releases;

/// <summary>
/// The tags of public images, read anonymously from their registry through the distribution API: Docker Hub for a
/// repository without a registry host, as <c>caddy</c>, otherwise the host it names, as <c>ghcr.io</c>
/// </summary>
public sealed partial class ImageRegistry
{
    #region Constants

    /// <summary>
    /// The registry of a repository without a host
    /// </summary>
    private const string DockerHub = "registry-1.docker.io";

    #endregion

    #region Fields

    /// <summary>
    /// The client of the registries
    /// </summary>
    private readonly HttpClient _http;

    #endregion

    #region Constructor

    /// <summary>
    /// Creates the reader
    /// </summary>
    /// <param name="http">The client of the registries</param>
    public ImageRegistry(HttpClient http)
    {
        this._http = http;
    }

    #endregion

    #region Public methods

    /// <summary>
    /// The highest release version among the tags of a repository
    /// </summary>
    /// <param name="repository">The repository, as <c>caddy</c> or <c>ghcr.io/luxhpa/luxdsp</c></param>
    /// <param name="releaseTags">Its release tags</param>
    /// <param name="cancellation">Cancels the requests</param>
    /// <returns>The version, or <see langword="null"/> when no tag is a release version</returns>
    public async Task<SemanticVersion?> HighestVersionAsync(
        string repository, Regex releaseTags, CancellationToken cancellation)
    {
        (string host, string path) = Locate(repository);
        List<string> tags = [];
        string? token = null;
        Uri? next = new Uri($"https://{host}/v2/{path}/tags/list?n=1000");
        while (next is not null)
        {
            using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, next);
            if (token is not null)
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

            using HttpResponseMessage response = await this._http.SendAsync(request, cancellation);
            if (response.StatusCode == HttpStatusCode.Unauthorized && token is null)
            {
                token = await this.TokenAsync(response.Headers.WwwAuthenticate, cancellation);
                continue;
            }
            response.EnsureSuccessStatusCode();
            TagList list = await response.Content.ReadFromJsonAsync<TagList>(cancellation)
                ?? throw new InvalidOperationException($"{repository}: empty tag list");
            tags.AddRange(list.Tags ?? []);
            next = NextPage(response, next);
        }
        return SemanticVersion.Highest(tags, releaseTags);
    }

    /// <summary>
    /// The registry host and the path of a repository
    /// </summary>
    /// <param name="repository">The repository, as <c>caddy</c> or <c>ghcr.io/luxhpa/luxdsp</c></param>
    /// <returns>The host and the path within it</returns>
    internal static (string Host, string Path) Locate(string repository)
    {
        string[] parts = repository.Split('/', 2);
        if (parts.Length == 2 && (parts[0].Contains('.') || parts[0].Contains(':')))
            return (parts[0], parts[1]);

        return (DockerHub, parts.Length == 1 ? $"library/{repository}" : repository);
    }

    #endregion

    #region Private methods

    /// <summary>
    /// An anonymous token for the challenge of a registry
    /// </summary>
    /// <param name="challenges">The challenges of the answer that refused the request</param>
    /// <param name="cancellation">Cancels the request</param>
    /// <returns>The token</returns>
    private async Task<string> TokenAsync(HttpHeaderValueCollection<AuthenticationHeaderValue> challenges, CancellationToken cancellation)
    {
        AuthenticationHeaderValue bearer = challenges.First(challenge => challenge.Scheme.Equals("Bearer", StringComparison.OrdinalIgnoreCase));
        Dictionary<string, string> fields = ChallengeField().Matches(bearer.Parameter ?? string.Empty)
            .ToDictionary(match => match.Groups[1].Value, match => match.Groups[2].Value, StringComparer.OrdinalIgnoreCase);
        string query = string.Join('&', fields.Where(field => field.Key != "realm").Select(field => $"{field.Key}={Uri.EscapeDataString(field.Value)}"));
        TokenAnswer answer = await this._http.GetFromJsonAsync<TokenAnswer>($"{fields["realm"]}?{query}", cancellation)
            ?? throw new InvalidOperationException("empty registry token");
        return answer.Token ?? answer.AccessToken ?? throw new InvalidOperationException("registry token missing");
    }

    /// <summary>
    /// The next page of a tag list, from the <c>Link</c> header of its answer
    /// </summary>
    /// <param name="response">The answer of the current page</param>
    /// <param name="current">The address of the current page</param>
    /// <returns>The address of the next page, or <see langword="null"/> on the last one</returns>
    private static Uri? NextPage(HttpResponseMessage response, Uri current)
    {
        if (!response.Headers.TryGetValues("Link", out IEnumerable<string>? links))
            return null;

        Match next = NextLink().Match(string.Join(',', links));
        return next.Success ? new Uri(current, next.Groups[1].Value) : null;
    }

    /// <summary>
    /// A field of a Bearer challenge, as <c>realm="https://ghcr.io/token"</c>
    /// </summary>
    [GeneratedRegex(@"(\w+)=""([^""]*)""")]
    private static partial Regex ChallengeField();

    /// <summary>
    /// The address of the next page in a <c>Link</c> header
    /// </summary>
    [GeneratedRegex(@"<([^>]+)>;\s*rel=""next""")]
    private static partial Regex NextLink();

    #endregion

    #region Nested types

    /// <summary>
    /// A page of tags
    /// </summary>
    private sealed record TagList([property: JsonPropertyName("tags")] string[]? Tags);

    /// <summary>
    /// The answer of a token service; registries name the token one way or the other
    /// </summary>
    private sealed record TokenAnswer(
        [property: JsonPropertyName("token")] string? Token,
        [property: JsonPropertyName("access_token")] string? AccessToken);

    #endregion
}
