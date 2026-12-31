using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LuxOs.Panel.Catalog;

namespace LuxOs.Panel.Containers;

/// <summary>
/// The command interface of the LMS of the appliance, on the host network of the panel
/// </summary>
public sealed class LmsClient
{
    #region Static fields

    /// <summary>
    /// The address of the commands of LMS
    /// </summary>
    private static readonly Uri s_commands = new Uri($"http://127.0.0.1:{LmsBlueprint.WebPort}/jsonrpc.js");

    /// <summary>
    /// How long LMS has to answer after its container started
    /// </summary>
    private static readonly TimeSpan s_startup = TimeSpan.FromMinutes(10);

    #endregion

    #region Public methods

    /// <summary>
    /// Builds the library of LMS again from its music folders, once LMS answers: a backup leaves out the library, which
    /// LMS rebuilds from the music
    /// </summary>
    /// <param name="cancellation">Cancels the requests</param>
    /// <returns>A task that completes when LMS started the scan</returns>
    public async Task RebuildLibraryAsync(CancellationToken cancellation)
    {
        using HttpClient client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        limit.CancelAfter(s_startup);
        while (true)
        {
            try
            {
                using HttpResponseMessage status = await SendAsync(client, ["serverstatus", "0", "0"], limit.Token);
                if (status.IsSuccessStatusCode)
                    break;
            }
            catch (HttpRequestException)
            {
                // LMS is still starting
            }
            await Task.Delay(2000, limit.Token);
        }

        using HttpResponseMessage scan = await SendAsync(client, ["wipecache"], cancellation);
        scan.EnsureSuccessStatusCode();
    }

    #endregion

    #region Private methods

    /// <summary>
    /// Sends a command to the server, for no player
    /// </summary>
    /// <param name="client">The client</param>
    /// <param name="command">The command and its arguments</param>
    /// <param name="cancellation">Cancels the request</param>
    /// <returns>The response</returns>
    private static Task<HttpResponseMessage> SendAsync(HttpClient client, string[] command, CancellationToken cancellation)
    {
        JsonObject request = new JsonObject
        {
            ["id"] = 1,
            ["method"] = "slim.request",
            ["params"] = new JsonArray(string.Empty, new JsonArray(command.Select(word => (JsonNode)word).ToArray())),
        };
        return client.PostAsJsonAsync(s_commands, request, cancellation);
    }

    #endregion
}
