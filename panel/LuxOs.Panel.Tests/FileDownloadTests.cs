using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using LuxOs.Panel.Player;
using LuxOs.Panel.Releases;

namespace LuxOs.Panel.Tests;

/// <summary>
/// The bundle of Lux OS resumes from the part on disk and goes to RAUC only when it matches its checksum
/// </summary>
public sealed class FileDownloadTests : IDisposable
{
    #region Fields

    /// <summary>
    /// The content of the bundle
    /// </summary>
    private readonly byte[] _bundle = RandomNumberGenerator.GetBytes(300_000);

    /// <summary>
    /// The folder of the download
    /// </summary>
    private readonly string _folder = Directory.CreateTempSubdirectory("bundle-download-").FullName;

    #endregion

    #region Public methods

    /// <inheritdoc />
    public void Dispose()
    {
        Directory.Delete(this._folder, true);
    }

    [Fact]
    public async Task DownloadResumesFromThePartOnDisk()
    {
        string path = Path.Combine(this._folder, "luxos-1.2.0.raucb");
        await File.WriteAllBytesAsync(path, this._bundle[..120_000]);
        Server server = new Server(this._bundle, true);

        await new FileDownload(new HttpClient(server)).DownloadAsync(new Uri("https://example.test/luxos-1.2.0.raucb"), path, _ => { }, CancellationToken.None);

        Assert.Equal(120_000, server.FirstByte);
        await this.VerifyAsync(path);
    }

    [Fact]
    public async Task ServerWithoutRangesSendsTheWholeBundleAgain()
    {
        string path = Path.Combine(this._folder, "luxos-1.2.0.raucb");
        await File.WriteAllBytesAsync(path, this._bundle[..120_000]);

        await new FileDownload(new HttpClient(new Server(this._bundle, false))).DownloadAsync(new Uri("https://example.test/luxos-1.2.0.raucb"), path, _ => { }, CancellationToken.None);

        await this.VerifyAsync(path);
    }

    [Fact]
    public async Task CompleteBundleOnDiskIsKept()
    {
        string path = Path.Combine(this._folder, "luxos-1.2.0.raucb");
        await File.WriteAllBytesAsync(path, this._bundle);

        await new FileDownload(new HttpClient(new Server(this._bundle, true))).DownloadAsync(new Uri("https://example.test/luxos-1.2.0.raucb"), path, _ => { }, CancellationToken.None);

        await this.VerifyAsync(path);
    }

    [Fact]
    public async Task FileThatDoesNotFitIsNotDownloaded()
    {
        string path = Path.Combine(this._folder, "luxos-1.2.0.raucb");

        await Assert.ThrowsAsync<InvalidOperationException>(() => new FileDownload(new HttpClient(new Server(this._bundle, false) { Declared = 1L << 60 }))
            .DownloadAsync(new Uri("https://example.test/luxos-1.2.0.raucb"), path, _ => { }, CancellationToken.None));

        Assert.False(File.Exists(path));
    }

    #endregion

    #region Private methods

    /// <summary>
    /// Checks the bundle on disk against the checksums of its release
    /// </summary>
    /// <param name="path">The bundle</param>
    /// <returns>A task that completes when the bundle matches its checksum</returns>
    private async Task VerifyAsync(string path)
    {
        ChecksumList sums = ChecksumList.Parse(
            $"{new string('0', 64)}  luxos.iso\n{Convert.ToHexStringLower(SHA256.HashData(this._bundle))}  luxos-1.2.0.raucb\n");
        await using FileStream file = File.OpenRead(path);
        await sums.VerifyAsync("luxos-1.2.0.raucb", file, CancellationToken.None);
    }

    #endregion

    #region Nested types

    /// <summary>
    /// A server of the bundle, with or without ranges as GitHub serves them
    /// </summary>
    /// <param name="content">The bundle</param>
    /// <param name="ranges">Whether it answers a range request with the range</param>
    private sealed class Server(byte[] content, bool ranges) : HttpMessageHandler
    {
        /// <summary>
        /// The first byte of the last answer
        /// </summary>
        public long FirstByte { get; private set; }

        /// <summary>
        /// The size it declares, the one of the bundle unless set
        /// </summary>
        public long? Declared { get; init; }

        /// <inheritdoc />
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            long from = ranges ? request.Headers.Range?.Ranges.Single().From ?? 0 : 0;
            this.FirstByte = from;
            if (from >= content.Length)
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.RequestedRangeNotSatisfiable));

            HttpResponseMessage response = new HttpResponseMessage(from > 0 ? HttpStatusCode.PartialContent : HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(content, (int)from, content.Length - (int)from),
            };
            response.Content.Headers.ContentLength = this.Declared ?? content.Length - from;
            if (from > 0)
                response.Content.Headers.ContentRange = new ContentRangeHeaderValue(from, content.Length - 1, content.Length);
            return Task.FromResult(response);
        }
    }

    #endregion
}
