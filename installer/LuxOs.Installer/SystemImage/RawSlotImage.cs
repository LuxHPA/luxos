using System.Security.Cryptography;
using LuxOs.Installer.Commands;

namespace LuxOs.Installer.SystemImage;

/// <summary>
/// A system as the raw image of a slot, copied byte for byte into the slot; its SHA-256, in the format of
/// <c>sha256sum</c>, is in the file of the same name with <c>.sha256</c> added. The copy is checked against the
/// SHA-256 while it is written, then read back from the disk, past the cache of the kernel, and checked again
/// </summary>
public sealed class RawSlotImage : ISystemImage
{
    #region Constants

    /// <summary>
    /// The size of the blocks copied
    /// </summary>
    private const int BlockBytes = 4 * 1024 * 1024;

    #endregion

    #region Fields

    /// <summary>
    /// The image
    /// </summary>
    private readonly string _path;

    /// <summary>
    /// The runner of the commands
    /// </summary>
    private readonly ICommandRunner _commands;

    #endregion

    #region Constructor

    /// <summary>
    /// Creates the system
    /// </summary>
    /// <param name="path">The raw image of a slot</param>
    /// <param name="grubConfig">The GRUB configuration of the boot partition</param>
    /// <param name="commands">The runner of the commands</param>
    public RawSlotImage(string path, string grubConfig, ICommandRunner commands)
    {
        this._path = path;
        this.GrubConfig = grubConfig;
        this._commands = commands;
    }

    #endregion

    #region Public methods

    /// <inheritdoc />
    public void Check(long slotBytes)
    {
        foreach (string file in new[] { this._path, this.ChecksumPath, this.GrubConfig }.Where(file => !File.Exists(file)))
            throw new InvalidOperationException($"{file} is missing");
        long bytes = new FileInfo(this._path).Length;
        if (bytes > slotBytes)
            throw new InvalidOperationException($"{this._path} is {bytes} bytes, larger than the slot ({slotBytes} bytes)");
        _ = this.ExpectedHash;
    }

    /// <inheritdoc />
    public async Task WriteAsync(string slot, IProgress<double> progress, CancellationToken cancellationToken)
    {
        await using FileStream source = new FileStream(this._path, FileMode.Open, FileAccess.Read, FileShare.Read, BlockBytes, FileOptions.SequentialScan);
        await using FileStream target = new FileStream(slot, FileMode.Open, FileAccess.Write, FileShare.ReadWrite, 0);
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] block = new byte[BlockBytes];
        long copied = 0;
        int read;
        while ((read = await source.ReadAsync(block, cancellationToken)) > 0)
        {
            hash.AppendData(block, 0, read);
            await target.WriteAsync(block.AsMemory(0, read), cancellationToken);
            copied += read;
            progress.Report((double)copied / source.Length);
        }
        target.Flush(flushToDisk: true);

        if (Convert.ToHexStringLower(hash.GetHashAndReset()) != this.ExpectedHash)
            throw new InvalidOperationException($"{this._path} does not match its SHA-256: the stick is damaged");
    }

    /// <inheritdoc />
    public async Task VerifyAsync(string slot, IProgress<double> progress, CancellationToken cancellationToken)
    {
        // The pages of the slot still in the cache of the kernel would be read in place of the disk
        await this._commands.RunAsync("blockdev", ["--flushbufs", slot], cancellationToken);

        long length = new FileInfo(this._path).Length;
        await using FileStream target = new FileStream(slot, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 0);
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] block = new byte[BlockBytes];
        long verified = 0;
        while (verified < length)
        {
            int read = await target.ReadAsync(block.AsMemory(0, (int)Math.Min(BlockBytes, length - verified)), cancellationToken);
            hash.AppendData(block, 0, read);
            verified += read;
            progress.Report((double)verified / length);
        }

        if (Convert.ToHexStringLower(hash.GetHashAndReset()) != this.ExpectedHash)
            throw new InvalidOperationException($"{slot} does not match the system written into it: the disk is faulty");
    }

    #endregion

    #region Properties

    /// <inheritdoc />
    public string GrubConfig { get; }

    /// <summary>
    /// The file with the SHA-256 of the image
    /// </summary>
    private string ChecksumPath => this._path + ".sha256";

    /// <summary>
    /// The SHA-256 of the image, in lower-case hex, from its checksum file
    /// </summary>
    private string ExpectedHash =>
        File.ReadAllText(this.ChecksumPath).Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() is { Length: 64 } hex && hex.All(char.IsAsciiHexDigit)
            ? hex.ToLowerInvariant()
            : throw new InvalidOperationException($"{this.ChecksumPath} holds no SHA-256");

    #endregion
}
