using System.Security.Cryptography;
using System.Text;
using LuxOs.Panel.Player;

namespace LuxOs.Panel.Tests;

/// <summary>
/// The archive of LuxPlayer goes on the host only when it matches the checksum of its release
/// </summary>
public sealed class ChecksumListTests
{
    #region Fields

    /// <summary>
    /// The content of the archive
    /// </summary>
    private readonly byte[] _archive = Encoding.UTF8.GetBytes("luxplayer archive");

    #endregion

    #region Public methods

    [Fact]
    public async Task MatchingArchivePasses()
    {
        ChecksumList list = ChecksumList.Parse(this.Sums());

        await list.VerifyAsync("luxplayer-linux-x64.tar.gz", new MemoryStream(this._archive), CancellationToken.None);
    }

    [Fact]
    public async Task AlteredArchiveFails()
    {
        ChecksumList list = ChecksumList.Parse(this.Sums());
        byte[] altered = [.. this._archive, 0];

        await Assert.ThrowsAsync<InvalidDataException>(() => list.VerifyAsync("luxplayer-linux-x64.tar.gz", new MemoryStream(altered), CancellationToken.None));
    }

    [Fact]
    public async Task ArchiveWithoutChecksumFails()
    {
        ChecksumList list = ChecksumList.Parse(this.Sums());

        await Assert.ThrowsAsync<InvalidDataException>(() => list.VerifyAsync("luxplayer-linux-arm64.tar.gz", new MemoryStream(this._archive), CancellationToken.None));
    }

    [Fact]
    public void LineThatIsNoChecksumFails()
    {
        Assert.Throws<FormatException>(() => ChecksumList.Parse("not a checksum  luxplayer-linux-x64.tar.gz\n"));
    }

    #endregion

    #region Private methods

    /// <summary>
    /// A checksums file as the releases publish it, with the binary marker on one line
    /// </summary>
    /// <returns>The content of the file</returns>
    private string Sums() =>
        $"{new string('0', 64)}  luxplayer-amd64.deb\n{Convert.ToHexStringLower(SHA256.HashData(this._archive))} *luxplayer-linux-x64.tar.gz\n";

    #endregion
}
