using System.Security.Cryptography;

namespace LuxOs.Panel.Player;

/// <summary>
/// A <c>SHA256SUMS</c> file as <c>sha256sum</c> writes it: one line per file, the hexadecimal digest, a space, a space
/// or a star, the file name
/// </summary>
public sealed class ChecksumList
{
    #region Fields

    /// <summary>
    /// The digests, by file name
    /// </summary>
    private readonly Dictionary<string, byte[]> _digests;

    #endregion

    #region Constructor

    /// <summary>
    /// Creates the list
    /// </summary>
    /// <param name="digests">The digests, by file name</param>
    private ChecksumList(Dictionary<string, byte[]> digests)
    {
        this._digests = digests;
    }

    #endregion

    #region Public methods

    /// <summary>
    /// Reads a checksums file
    /// </summary>
    /// <param name="text">The content of the file</param>
    /// <returns>The list</returns>
    /// <exception cref="FormatException">A line is not a SHA-256 digest followed by a file name</exception>
    public static ChecksumList Parse(string text)
    {
        Dictionary<string, byte[]> digests = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (string line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int space = line.IndexOf(' ');
            if (space != 64 || line.Length < 67 || (line[65] != ' ' && line[65] != '*'))
                throw new FormatException($"not a SHA-256 checksum line: {line}");

            digests[line[66..]] = Convert.FromHexString(line[..64]);
        }
        return new ChecksumList(digests);
    }

    /// <summary>
    /// Checks a file against its digest
    /// </summary>
    /// <param name="name">The name of the file in the list</param>
    /// <param name="content">The content of the file, read to its end</param>
    /// <param name="cancellation">Cancels the reading</param>
    /// <returns>A task that completes when the file matches its digest</returns>
    /// <exception cref="InvalidDataException">The list has no digest for the file, or the file does not match it</exception>
    public async Task VerifyAsync(string name, Stream content, CancellationToken cancellation)
    {
        if (!this._digests.TryGetValue(name, out byte[]? expected))
            throw new InvalidDataException($"{name} has no checksum");

        byte[] actual = await SHA256.HashDataAsync(content, cancellation);
        if (!CryptographicOperations.FixedTimeEquals(actual, expected))
            throw new InvalidDataException($"{name} does not match its checksum");
    }

    #endregion
}
