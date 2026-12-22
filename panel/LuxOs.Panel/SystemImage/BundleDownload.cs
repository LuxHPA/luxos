using System.Net;
using System.Net.Http.Headers;

namespace LuxOs.Panel.SystemImage;

/// <summary>
/// The download of a large file that resumes where it stopped: the part already on disk is kept and the rest is asked
/// for with a <c>Range</c> request. Each attempt asks the published address again, so a signed address it redirects to,
/// which expires, is a fresh one
/// </summary>
public sealed class BundleDownload
{
    #region Constants

    /// <summary>
    /// The attempts of one download
    /// </summary>
    private const int Attempts = 5;

    /// <summary>
    /// The size of a read
    /// </summary>
    private const int BufferSize = 1 << 20;

    #endregion

    #region Static fields

    /// <summary>
    /// The time a read waits for data before the attempt is given up as stalled
    /// </summary>
    private static readonly TimeSpan s_stall = TimeSpan.FromMinutes(1);

    #endregion

    #region Fields

    /// <summary>
    /// The client of the downloads
    /// </summary>
    private readonly HttpClient _http;

    #endregion

    #region Constructor

    /// <summary>
    /// Creates the download
    /// </summary>
    /// <param name="http">The client of the downloads</param>
    public BundleDownload(HttpClient http)
    {
        this._http = http;
    }

    #endregion

    #region Public methods

    /// <summary>
    /// Downloads a file, or the part of it not yet on disk
    /// </summary>
    /// <param name="source">The published address</param>
    /// <param name="path">The file, complete or partial from an earlier download</param>
    /// <param name="progress">Receives the percentage downloaded</param>
    /// <param name="cancellation">Cancels the download, which keeps the part on disk</param>
    /// <returns>A task that completes when the file is complete</returns>
    public async Task DownloadAsync(Uri source, string path, Action<int> progress, CancellationToken cancellation)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                await this.ContinueAsync(source, path, progress, cancellation);
                return;
            }
            catch (Exception error) when (attempt < Attempts && !cancellation.IsCancellationRequested
                                          && error is HttpRequestException or IOException or OperationCanceledException)
            {
                await Task.Delay(TimeSpan.FromSeconds(attempt * 2), cancellation);
            }
        }
    }

    #endregion

    #region Private methods

    /// <summary>
    /// Asks for the part of the file not on disk and appends it; a server that answers with the whole file has it written
    /// from the start
    /// </summary>
    /// <param name="source">The published address</param>
    /// <param name="path">The file</param>
    /// <param name="progress">Receives the percentage downloaded</param>
    /// <param name="cancellation">Cancels the download</param>
    /// <returns>A task that completes when the file is complete</returns>
    private async Task ContinueAsync(Uri source, string path, Action<int> progress, CancellationToken cancellation)
    {
        long have = File.Exists(path) ? new FileInfo(path).Length : 0;
        using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, source);
        if (have > 0)
            request.Headers.Range = new RangeHeaderValue(have, null);

        using HttpResponseMessage response = await this._http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellation);
        // The part on disk is the whole file
        if (response.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable && have > 0)
        {
            progress(100);
            return;
        }
        response.EnsureSuccessStatusCode();

        bool resumed = response.StatusCode == HttpStatusCode.PartialContent;
        long? length = resumed ? response.Content.Headers.ContentRange?.Length : response.Content.Headers.ContentLength;
        if (!resumed)
            have = 0;

        await using Stream body = await response.Content.ReadAsStreamAsync(cancellation);
        await using FileStream file = new FileStream(path, resumed ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.None, BufferSize, true);
        byte[] buffer = new byte[BufferSize];
        int reported = -1;
        while (true)
        {
            using CancellationTokenSource stall = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            stall.CancelAfter(s_stall);
            int read = await body.ReadAsync(buffer, stall.Token);
            if (read == 0)
                break;

            await file.WriteAsync(buffer.AsMemory(0, read), cancellation);
            have += read;
            int percent = length is > 0 ? (int)(100 * have / length.Value) : 0;
            if (percent != reported)
            {
                reported = percent;
                progress(percent);
            }
        }
        if (length is long expected && have != expected)
            throw new IOException($"the download ended at {have} of {expected} bytes");
    }

    #endregion
}
