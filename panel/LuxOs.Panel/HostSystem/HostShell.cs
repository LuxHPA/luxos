using System.Diagnostics;
using LuxOs.Commands;

namespace LuxOs.Panel.HostSystem;

/// <summary>
/// The programs of the host, run in its namespaces through <c>nsenter</c> on its first process: the panel runs in a
/// container that shares the processes of the host, and the programs it runs here see the mounts, the disks, the users
/// and the network of the host, with the tools of the host, as the ZFS tools that match its kernel module
/// </summary>
public sealed class HostShell
{
    #region Constants

    /// <summary>
    /// The shell command that writes its standard input in the file of its first argument and waits for the disk
    /// </summary>
    private const string Store = "cat > \"$1\" && sync \"$1\"";

    #endregion

    #region Public methods

    /// <summary>
    /// Runs a program of the host to its end
    /// </summary>
    /// <param name="program">The program, as <c>zpool</c></param>
    /// <param name="arguments">Its arguments</param>
    /// <param name="input">What it reads on its standard input, or <see langword="null"/> for nothing</param>
    /// <param name="cancellation">Cancels the run, which kills the program</param>
    /// <returns>What it wrote on its standard output</returns>
    /// <exception cref="HostCommandException">The program ended with an error</exception>
    public Task<string> RunAsync(string program, IReadOnlyList<string> arguments, string? input, CancellationToken cancellation) =>
        CompleteAsync(program, Start(program, arguments), input, cancellation);

    /// <summary>
    /// Waits for the end of a program just started
    /// </summary>
    /// <param name="program">The program, as <c>sync</c></param>
    /// <param name="started">Its process, disposed at its end</param>
    /// <param name="input">What it reads on its standard input, or <see langword="null"/> for nothing</param>
    /// <param name="cancellation">Cancels the run, which kills the program</param>
    /// <returns>What it wrote on its standard output</returns>
    /// <exception cref="HostCommandException">The program ended with an error</exception>
    public static async Task<string> CompleteAsync(string program, Process started, string? input, CancellationToken cancellation)
    {
        using Process process = started;
        ProgramOutcome outcome;
        try
        {
            outcome = await Programs.CompleteAsync(process, input, cancellation);
        }
        catch (OperationCanceledException)
        {
            process.Kill(true);
            throw;
        }
        if (outcome.ExitCode != 0)
            throw new HostCommandException(program, outcome.ExitCode, outcome.Error.Trim());
        return outcome.Output;
    }

    /// <summary>
    /// Runs a program of the host to its end, handing each line of its standard output over as it comes
    /// </summary>
    /// <param name="program">The program, as <c>rauc</c></param>
    /// <param name="arguments">Its arguments</param>
    /// <param name="line">Receives each line of the standard output</param>
    /// <param name="cancellation">Cancels the run, which kills the program</param>
    /// <returns>A task that completes when the program ended</returns>
    /// <exception cref="HostCommandException">The program ended with an error</exception>
    public async Task RunLinesAsync(string program, IReadOnlyList<string> arguments, Action<string> line, CancellationToken cancellation)
    {
        using Process process = Start(program, arguments);
        process.StandardInput.Close();
        Task<string> error = process.StandardError.ReadToEndAsync(cancellation);
        try
        {
            while (await process.StandardOutput.ReadLineAsync(cancellation) is string read)
                line(read);
            await process.WaitForExitAsync(cancellation);
        }
        catch (OperationCanceledException)
        {
            process.Kill(true);
            throw;
        }
        if (process.ExitCode != 0)
            throw new HostCommandException(program, process.ExitCode, (await error).Trim());
    }

    /// <summary>
    /// Writes a file of the host, with its folders, and gives it a mode; a power cut leaves the file as it was or whole,
    /// and once the task completes it leaves the new one
    /// </summary>
    /// <param name="path">The path on the host</param>
    /// <param name="content">The content</param>
    /// <param name="mode">The mode, in octal as <c>0644</c></param>
    /// <param name="cancellation">Cancels the writing</param>
    /// <returns>A task that completes when the file is written</returns>
    public Task WriteFileAsync(string path, string content, string mode, CancellationToken cancellation) =>
        this.RunAsync("sh", WriteArguments(path, mode), content, cancellation);

    /// <summary>
    /// Opens a file of the host for reading, through a program of the host that writes it out
    /// </summary>
    /// <param name="path">The path on the host</param>
    /// <returns>The content, a stream that reports at its end a file that could not be read</returns>
    public Stream OpenRead(string path) => new HostFileStream(Start("cat", [path]), false);

    /// <summary>
    /// Creates or replaces a file of the host, readable by root only, through a program of the host that writes what it
    /// is given and waits for the disk
    /// </summary>
    /// <param name="path">The path on the host</param>
    /// <returns>The content, a stream that reports when it is closed a file that could not be written</returns>
    public Stream OpenWrite(string path) => new HostFileStream(Start("sh", ["-c", $"umask 077 && {Store}", "sh", path]), true);

    /// <summary>
    /// The arguments of <c>nsenter</c> that run a program in the namespaces of the first process of the host
    /// </summary>
    /// <param name="program">The program</param>
    /// <param name="arguments">Its arguments</param>
    /// <returns>The arguments</returns>
    internal static IReadOnlyList<string> HostArguments(string program, IReadOnlyList<string> arguments) =>
        ["--target", "1", "--mount", "--uts", "--ipc", "--net", "--pid", "--", program, .. arguments];

    /// <summary>
    /// The arguments of <c>sh</c> that write its standard input next to a file and put it in the place of the file
    /// </summary>
    /// <param name="path">The file</param>
    /// <param name="mode">Its mode, in octal</param>
    /// <returns>The arguments</returns>
    internal static IReadOnlyList<string> WriteArguments(string path, string mode) =>
        ["-c", $"umask 077 && mkdir -p \"$(dirname \"$1\")\" && {Store} && chmod \"$2\" \"$1\" && mv -f \"$1\" \"$3\" && sync \"$3\"", "sh", $"{path}.new", mode, path];

    #endregion

    #region Private methods

    /// <summary>
    /// Starts a program of the host with its standard streams redirected
    /// </summary>
    /// <param name="program">The program</param>
    /// <param name="arguments">Its arguments</param>
    /// <returns>The process</returns>
    private static Process Start(string program, IReadOnlyList<string> arguments) => Programs.Start("nsenter", HostArguments(program, arguments));

    #endregion
}

/// <summary>
/// The content of a file of the host as the standard output of a program that reads it, or the standard input of a
/// program that writes it; its end waits for the program and reports its error
/// </summary>
/// <param name="process">The program</param>
/// <param name="writing">Whether the stream writes the file</param>
internal sealed class HostFileStream(Process process, bool writing) : Stream
{
    #region Fields

    /// <summary>
    /// What the program writes on its standard error
    /// </summary>
    private readonly Task<string> _error = process.StandardError.ReadToEndAsync();

    /// <summary>
    /// Whether the program ended
    /// </summary>
    private bool _ended;

    /// <summary>
    /// Whether the reader read up to the end of the file
    /// </summary>
    private bool _drained;

    #endregion

    #region Public methods

    /// <inheritdoc />
    public override int Read(byte[] buffer, int offset, int count) => this.Took(this.Inner.Read(buffer, offset, count));

    /// <inheritdoc />
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
        this.Took(await this.Inner.ReadAsync(buffer, cancellationToken));

    /// <inheritdoc />
    public override void Write(byte[] buffer, int offset, int count) => this.Inner.Write(buffer, offset, count);

    /// <inheritdoc />
    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) => this.Inner.WriteAsync(buffer, cancellationToken);

    /// <inheritdoc />
    public override void Flush() => this.Inner.Flush();

    /// <inheritdoc />
    public override Task FlushAsync(CancellationToken cancellationToken) => this.Inner.FlushAsync(cancellationToken);

    /// <inheritdoc />
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    /// <inheritdoc />
    public override void SetLength(long value) => throw new NotSupportedException();

    /// <inheritdoc />
    public override async ValueTask DisposeAsync()
    {
        if (!this._ended)
        {
            this._ended = true;
            // The end of the input tells a writer the file is complete; the end of the output tells the program of a
            // reader that stopped early to stop, which it does with a broken pipe: only a file read to its end has
            // errors to report
            process.StandardInput.Close();
            if (!writing)
                process.StandardOutput.Close();
            // Dispose waits for this on the thread of the page, which could not run what follows
            await process.WaitForExitAsync().ConfigureAwait(false);
            string error = (await this._error.ConfigureAwait(false)).Trim();
            int code = process.ExitCode;
            process.Dispose();
            if (code != 0 && (writing || (this._drained && error.Length > 0)))
                throw new HostCommandException(writing ? "write" : "read", code, error);
        }
        await base.DisposeAsync().ConfigureAwait(false);
    }

    #endregion

    #region Private methods

    /// <summary>
    /// Notes the end of the file when a read takes nothing
    /// </summary>
    /// <param name="count">The bytes the read took</param>
    /// <returns>The bytes the read took</returns>
    private int Took(int count)
    {
        if (count == 0)
            this._drained = true;
        return count;
    }

    #endregion

    #region Protected methods

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing && !this._ended)
            this.DisposeAsync().AsTask().GetAwaiter().GetResult();
        base.Dispose(disposing);
    }

    #endregion

    #region Properties

    /// <inheritdoc />
    public override bool CanRead => !writing;

    /// <inheritdoc />
    public override bool CanSeek => false;

    /// <inheritdoc />
    public override bool CanWrite => writing;

    /// <inheritdoc />
    public override long Length => throw new NotSupportedException();

    /// <inheritdoc />
    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    /// <summary>
    /// The stream of the program
    /// </summary>
    private Stream Inner => writing ? process.StandardInput.BaseStream : process.StandardOutput.BaseStream;

    #endregion
}

/// <summary>
/// A program of the host ended with an error
/// </summary>
/// <param name="program">The program</param>
/// <param name="exitCode">Its exit code</param>
/// <param name="error">What it wrote on its standard error</param>
public sealed class HostCommandException(string program, int exitCode, string error)
    : Exception(string.IsNullOrEmpty(error) ? $"{program} ended with code {exitCode}" : $"{program}: {error}")
{
    #region Properties

    /// <summary>
    /// What the program wrote on its standard error
    /// </summary>
    public string Error { get; } = error;

    #endregion
}
