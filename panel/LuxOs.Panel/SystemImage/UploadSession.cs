using System.Security.Cryptography;
using System.Text;

namespace LuxOs.Panel.SystemImage;

/// <summary>
/// A file that arrives in pieces over HTTP, one piece at a time: each piece goes where the file ends, so a client that
/// lost its connection asks how much arrived and goes on from there. Each request carries the ticket of the session,
/// which only the page that began it knows
/// </summary>
internal sealed class UploadSession
{
    #region Constants

    /// <summary>
    /// The size of a read of a piece
    /// </summary>
    private const int BufferSize = 1 << 20;

    #endregion

    #region Static fields

    /// <summary>
    /// The time a piece waits for the one before it, as one whose connection dropped and that the server has yet to end
    /// </summary>
    private static readonly TimeSpan s_wait = TimeSpan.FromSeconds(30);

    #endregion

    #region Fields

    /// <summary>
    /// Lets one piece be written at a time
    /// </summary>
    private readonly SemaphoreSlim _writing = new SemaphoreSlim(1, 1);

    /// <summary>
    /// Ends the session
    /// </summary>
    private readonly CancellationTokenSource _ending = new CancellationTokenSource();

    /// <summary>
    /// The bytes the file holds
    /// </summary>
    private long _received;

    #endregion

    #region Constructor

    /// <summary>
    /// Begins the session with an empty file
    /// </summary>
    /// <param name="path">The file</param>
    /// <param name="size">The size the file has once complete</param>
    public UploadSession(string path, long size)
    {
        this.Path = path;
        this.Size = size;
        this.Ticket = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        File.Create(path).Dispose();
    }

    #endregion

    #region Public methods

    /// <summary>
    /// Whether a request carries the ticket of the session
    /// </summary>
    /// <param name="ticket">The ticket of the request</param>
    /// <returns>Whether it is the ticket of the session</returns>
    public bool Holds(string? ticket) =>
        ticket is not null && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(ticket), Encoding.ASCII.GetBytes(this.Ticket));

    /// <summary>
    /// Writes a piece at the end of the file; a piece cut short by its connection leaves in the file what arrived of it
    /// </summary>
    /// <param name="offset">Where the piece starts in the file, which must be where the file ends</param>
    /// <param name="body">The piece</param>
    /// <param name="aborted">Raised when the client goes</param>
    /// <returns>What became of the piece</returns>
    public async Task<PieceOutcome> AppendAsync(long offset, Stream body, CancellationToken aborted)
    {
        try
        {
            if (!await this._writing.WaitAsync(s_wait, aborted))
                return PieceOutcome.Elsewhere;
        }
        catch (OperationCanceledException)
        {
            return PieceOutcome.Interrupted;
        }

        try
        {
            if (this._ending.IsCancellationRequested)
                return PieceOutcome.Ended;
            if (offset != this.Received || this.Received == this.Size)
                return PieceOutcome.Elsewhere;

            using CancellationTokenSource reading = CancellationTokenSource.CreateLinkedTokenSource(aborted, this._ending.Token);
            await using FileStream file = new FileStream(this.Path, FileMode.Open, FileAccess.Write, FileShare.Read, 1, true);
            file.Position = this.Received;
            byte[] buffer = new byte[BufferSize];
            while (true)
            {
                int read;
                try
                {
                    read = await body.ReadAsync(buffer, reading.Token);
                }
                catch (Exception error) when (error is IOException or OperationCanceledException or BadHttpRequestException)
                {
                    return this._ending.IsCancellationRequested ? PieceOutcome.Ended : PieceOutcome.Interrupted;
                }
                if (read == 0)
                    break;
                if (this.Received + read > this.Size)
                    return PieceOutcome.TooLong;

                // A write stopped halfway would leave the file longer than the bytes counted
                await file.WriteAsync(buffer.AsMemory(0, read), CancellationToken.None);
                Interlocked.Add(ref this._received, read);
            }
            return this.Received == this.Size ? PieceOutcome.Complete : PieceOutcome.Appended;
        }
        finally
        {
            this._writing.Release();
        }
    }

    /// <summary>
    /// Ends the session: the piece being written stops, and every later request finds the session ended
    /// </summary>
    /// <returns>A task that completes when no piece is being written</returns>
    public async Task EndAsync()
    {
        await this._ending.CancelAsync();
        await this._writing.WaitAsync();
        this._writing.Release();
    }

    #endregion

    #region Properties

    /// <summary>
    /// The file
    /// </summary>
    public string Path { get; }

    /// <summary>
    /// The size the file has once complete
    /// </summary>
    public long Size { get; }

    /// <summary>
    /// The secret the requests of the session carry
    /// </summary>
    public string Ticket { get; }

    /// <summary>
    /// The bytes the file holds
    /// </summary>
    public long Received => Interlocked.Read(ref this._received);

    /// <summary>
    /// Raised when the session ends
    /// </summary>
    public CancellationToken Ending => this._ending.Token;

    #endregion
}

/// <summary>
/// What became of a piece of an upload
/// </summary>
internal enum PieceOutcome
{
    /// <summary>
    /// The piece is in the file, which is not complete yet
    /// </summary>
    Appended,

    /// <summary>
    /// The piece completed the file
    /// </summary>
    Complete,

    /// <summary>
    /// The piece does not start where the file ends, or the file is already complete: the client goes on from where it ends
    /// </summary>
    Elsewhere,

    /// <summary>
    /// The piece goes past the size of the file
    /// </summary>
    TooLong,

    /// <summary>
    /// The connection of the piece dropped; what arrived of it is in the file
    /// </summary>
    Interrupted,

    /// <summary>
    /// The session ended
    /// </summary>
    Ended,
}
