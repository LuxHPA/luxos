using System.Security.Cryptography;
using LuxOs.Panel.SystemImage;

namespace LuxOs.Panel.Tests;

/// <summary>
/// A bundle uploaded from a computer arrives in pieces that resume where the file ends, is refused before it arrives
/// when it cannot fit, and leaves nothing behind but the installed bundle while its slot waits for the restart
/// </summary>
public sealed class BundleUploadTests : IDisposable
{
    #region Fields

    /// <summary>
    /// The content of the bundle
    /// </summary>
    private readonly byte[] _bundle = RandomNumberGenerator.GetBytes(3_000_000);

    /// <summary>
    /// The folder of the upload
    /// </summary>
    private readonly string _folder = Directory.CreateTempSubdirectory("bundle-upload-").FullName;

    #endregion

    #region Public methods

    /// <inheritdoc />
    public void Dispose()
    {
        Directory.Delete(this._folder, true);
    }

    [Fact]
    public async Task PiecesInOrderMakeTheBundle()
    {
        UploadSession session = this.Session();

        Assert.Equal(PieceOutcome.Appended, await session.AppendAsync(0, this.Piece(0, 1_000_000), CancellationToken.None));
        Assert.Equal(PieceOutcome.Appended, await session.AppendAsync(1_000_000, this.Piece(1_000_000, 2_000_000), CancellationToken.None));
        Assert.Equal(PieceOutcome.Complete, await session.AppendAsync(2_000_000, this.Piece(2_000_000, 3_000_000), CancellationToken.None));

        Assert.Equal(this._bundle, await File.ReadAllBytesAsync(session.Path));
    }

    [Fact]
    public async Task PieceCutShortKeepsWhatArrivedAndTheUploadGoesOnFromThere()
    {
        UploadSession session = this.Session();

        Assert.Equal(PieceOutcome.Interrupted, await session.AppendAsync(0, new DroppingStream(this._bundle[..1_500_000], 700_000), CancellationToken.None));
        Assert.Equal(700_000, session.Received);
        Assert.Equal(PieceOutcome.Complete, await session.AppendAsync(session.Received, this.Piece(700_000, 3_000_000), CancellationToken.None));

        Assert.Equal(this._bundle, await File.ReadAllBytesAsync(session.Path));
    }

    [Theory]
    [InlineData(0L)]
    [InlineData(500_000L)]
    [InlineData(1_500_000L)]
    public async Task PieceThatDoesNotStartWhereTheFileEndsIsNotWritten(long offset)
    {
        UploadSession session = this.Session();
        await session.AppendAsync(0, this.Piece(0, 1_000_000), CancellationToken.None);

        Assert.Equal(PieceOutcome.Elsewhere, await session.AppendAsync(offset, this.Piece(offset, offset + 100_000), CancellationToken.None));
        Assert.Equal(1_000_000, session.Received);
        Assert.Equal(this._bundle[..1_000_000], await File.ReadAllBytesAsync(session.Path));
    }

    [Fact]
    public async Task CompleteBundleTakesNoMorePieces()
    {
        UploadSession session = this.Session();
        await session.AppendAsync(0, this.Piece(0, 3_000_000), CancellationToken.None);

        Assert.Equal(PieceOutcome.Elsewhere, await session.AppendAsync(3_000_000, new MemoryStream(), CancellationToken.None));
    }

    [Fact]
    public async Task PiecePastTheSizeIsRefused()
    {
        UploadSession session = this.Session();
        await session.AppendAsync(0, this.Piece(0, 2_900_000), CancellationToken.None);

        Assert.Equal(PieceOutcome.TooLong, await session.AppendAsync(2_900_000, new MemoryStream(new byte[200_000]), CancellationToken.None));
        Assert.Equal(2_900_000, session.Received);
    }

    [Fact]
    public async Task EndedSessionTakesNoPieces()
    {
        UploadSession session = this.Session();
        await session.EndAsync();

        Assert.Equal(PieceOutcome.Ended, await session.AppendAsync(0, this.Piece(0, 1_000_000), CancellationToken.None));
        Assert.Equal(0, session.Received);
    }

    [Fact]
    public void OnlyTheTicketOfTheSessionIsHeld()
    {
        UploadSession session = this.Session();

        Assert.True(session.Holds(session.Ticket));
        Assert.False(session.Holds(null));
        Assert.False(session.Holds(this.Session().Ticket));
    }

    [Theory]
    [InlineData(0L, 10_000_000L, UploadRefusalReason.Unverified)]
    [InlineData(BundleUpload.MaxSize + 1, long.MaxValue, UploadRefusalReason.TooLarge)]
    [InlineData(900_000_000L, 899_999_999L, UploadRefusalReason.NoSpace)]
    public void BundleThatCannotArriveIsRefused(long size, long free, UploadRefusalReason reason)
    {
        Assert.Equal(reason, BundleUpload.Refusal(size, free)?.Reason);
    }

    [Fact]
    public void BundleThatFitsArrives()
    {
        Assert.Null(BundleUpload.Refusal(900_000_000, 900_000_000));
    }

    [Fact]
    public void StartDeletesEverythingButTheInstalledBundleWhileItsSlotWaits()
    {
        string[] files = [Path.Combine(this._folder, BundleUpload.PartName), Path.Combine(this._folder, BundleUpload.BundleName), Path.Combine(this._folder, BundleUpload.InstalledName)];

        Assert.Equal(files[..2], BundleUpload.Leftovers(files, true));
        Assert.Equal(files, BundleUpload.Leftovers(files, false));
    }

    [Fact]
    public void BundleDeclaresItsSystemAndVersion()
    {
        BundleInfo info = BundleInfo.Parse("""{"compatible":"luxos-x86-64","version":"0.4.0","description":null,"build":null,"format":"verity","hooks":[],"hash":"8f75e8a9","images":[{"system":{"artifact":null,"variant":null,"filename":"system.img","checksum":"4f992e1f","size":8388608,"hooks":[],"adaptive":[]}}]}""");

        Assert.Equal(new BundleInfo("luxos-x86-64", "0.4.0"), info);
    }

    #endregion

    #region Private methods

    /// <summary>
    /// A session of the bundle
    /// </summary>
    /// <returns>The session, with an empty file</returns>
    private UploadSession Session() => new UploadSession(Path.Combine(this._folder, Path.GetRandomFileName()), this._bundle.Length);

    /// <summary>
    /// A piece of the bundle
    /// </summary>
    /// <param name="start">Its first byte</param>
    /// <param name="end">The byte after its last</param>
    /// <returns>The piece</returns>
    private MemoryStream Piece(long start, long end) => new MemoryStream(this._bundle[(int)start..(int)end]);

    #endregion

    #region Nested types

    /// <summary>
    /// A body whose connection drops after some bytes
    /// </summary>
    /// <param name="content">The bytes sent</param>
    /// <param name="drop">The bytes after which the connection drops</param>
    private sealed class DroppingStream(byte[] content, int drop) : MemoryStream(content)
    {
        /// <inheritdoc />
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (this.Position >= drop)
                throw new IOException("the connection was reset");
            return await base.ReadAsync(buffer[..(int)Math.Min(buffer.Length, drop - this.Position)], cancellationToken);
        }
    }

    #endregion
}
