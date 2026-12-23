using System.Text.Json;
using LuxOs.Panel.Configuration;
using LuxOs.Panel.HostSystem;
using Microsoft.Extensions.Options;

namespace LuxOs.Panel.SystemImage;

/// <summary>
/// The bundle of Lux OS uploaded from a computer, one at a time: it arrives in pieces on the data partition, where a new
/// upload replaces the previous bundle; once complete RAUC reads it, and a bundle whose signature does not hold or that
/// is for another system is refused and deleted, while the others wait to be installed as a release is. An installed
/// bundle stays until the host boots the slot it wrote and confirms it: whatever else the panel finds of the uploads
/// when it starts is deleted
/// </summary>
public sealed class BundleUpload : BackgroundService
{
    #region Constants

    /// <summary>
    /// The largest bundle accepted
    /// </summary>
    public const long MaxSize = 4L << 30;

    /// <summary>
    /// The space of the data partition a bundle leaves free, so that it never fills the partition the services use
    /// </summary>
    public const long SpareSpace = 1L << 30;

    /// <summary>
    /// The file of the bundle while it arrives
    /// </summary>
    internal const string PartName = "bundle.part";

    /// <summary>
    /// The file of the bundle once complete
    /// </summary>
    internal const string BundleName = "bundle.raucb";

    /// <summary>
    /// The file of the bundle once installed
    /// </summary>
    internal const string InstalledName = "installed.raucb";

    #endregion

    #region Static fields

    /// <summary>
    /// How often a start of the panel on a slot on trial asks whether the system confirmed it
    /// </summary>
    private static readonly TimeSpan s_trialPoll = TimeSpan.FromSeconds(30);

    #endregion

    #region Fields

    /// <summary>
    /// The system image of the host
    /// </summary>
    private readonly ISystemImage _image;

    /// <summary>
    /// The update of the system
    /// </summary>
    private readonly SystemUpdate _update;

    /// <summary>
    /// The folder of the uploads, on the data partition
    /// </summary>
    private readonly string _folder;

    /// <summary>
    /// The log of the panel
    /// </summary>
    private readonly ILogger<BundleUpload> _logger;

    /// <summary>
    /// Guards the session and the state
    /// </summary>
    private readonly Lock _gate = new Lock();

    /// <summary>
    /// The session of the bundle that arrives or arrived, or <see langword="null"/> when there is none
    /// </summary>
    private UploadSession? _session;

    #endregion

    #region Constructor

    /// <summary>
    /// Creates the upload
    /// </summary>
    /// <param name="image">The system image of the host</param>
    /// <param name="update">The update of the system</param>
    /// <param name="options">The settings of the panel, with the data folder</param>
    /// <param name="logger">The log of the panel</param>
    public BundleUpload(ISystemImage image, SystemUpdate update, IOptions<PanelOptions> options, ILogger<BundleUpload> logger)
    {
        this._image = image;
        this._update = update;
        this._folder = Path.Combine(options.Value.DataRoot, "luxos.upload");
        this._logger = logger;
    }

    #endregion

    #region Public methods

    /// <summary>
    /// Begins the upload of a bundle in place of the previous one, if it fits
    /// </summary>
    /// <param name="name">The name of the file on the computer</param>
    /// <param name="size">Its size</param>
    /// <returns>The ticket of the requests of the upload, or <see langword="null"/> when the bundle is refused</returns>
    /// <exception cref="InvalidOperationException">A bundle is arriving, being read or installed</exception>
    public string? Begin(string name, long size)
    {
        UploadSession? session = null;
        lock (this._gate)
        {
            if (this.State?.Phase is UploadPhase.Receiving or UploadPhase.Inspecting or UploadPhase.Installing)
                throw new InvalidOperationException("a bundle is uploading");

            Directory.CreateDirectory(this._folder);
            foreach (string file in Directory.GetFiles(this._folder))
                File.Delete(file);
            this._session = null;
            UploadRefusal? refusal = Refusal(size, new DriveInfo(this._folder).AvailableFreeSpace);
            if (refusal is null)
                this._session = session = new UploadSession(Path.Combine(this._folder, PartName), size);
            this.State = new UploadState(refusal is null ? UploadPhase.Receiving : UploadPhase.Refused, name, size, 0, null, refusal);
        }
        this.Changed?.Invoke();
        return session?.Ticket;
    }

    /// <summary>
    /// The bytes of the bundle arrived so far
    /// </summary>
    /// <param name="ticket">The ticket of the request</param>
    /// <returns>The bytes, or <see langword="null"/> when the ticket is not the one of the upload</returns>
    public long? Received(string? ticket) => this._session is UploadSession session && session.Holds(ticket) ? session.Received : null;

    /// <summary>
    /// Writes a piece of the bundle; the piece that completes it has RAUC read it
    /// </summary>
    /// <param name="ticket">The ticket of the request</param>
    /// <param name="offset">Where the piece starts in the bundle</param>
    /// <param name="body">The piece</param>
    /// <param name="aborted">Raised when the client goes</param>
    /// <returns>What became of the piece and the bytes arrived so far</returns>
    internal async Task<(PieceOutcome Outcome, long Received)> AppendAsync(string? ticket, long offset, Stream body, CancellationToken aborted)
    {
        if (this._session is not UploadSession session || !session.Holds(ticket))
            return (PieceOutcome.Ended, 0);

        PieceOutcome outcome = await session.AppendAsync(offset, body, aborted);
        lock (this._gate)
        {
            if (this._session == session && this.State is { Phase: UploadPhase.Receiving } state)
                this.State = state with { Received = session.Received };
        }
        this.Changed?.Invoke();
        if (outcome == PieceOutcome.Complete)
            _ = this.InspectAsync(session);
        return (outcome, session.Received);
    }

    /// <summary>
    /// Ends an upload whose page could not send the rest of the bundle, which is deleted
    /// </summary>
    /// <param name="ticket">The ticket of the upload</param>
    /// <returns>A task that completes when the bundle is deleted</returns>
    public Task InterruptAsync(string ticket)
    {
        UploadSession? session = this._session;
        return session is not null && session.Holds(ticket) && this.State is { Phase: UploadPhase.Receiving } state
            ? this.EndAsync(session, state with { Phase = UploadPhase.Refused, Refusal = new UploadRefusal(UploadRefusalReason.Interrupted) })
            : Task.CompletedTask;
    }

    /// <summary>
    /// Gives up the bundle, unless it is being installed: the upload stops and the bundle is deleted
    /// </summary>
    /// <returns>A task that completes when the bundle is deleted</returns>
    public Task DiscardAsync()
    {
        UploadSession? session = this._session;
        if (this.State?.Phase == UploadPhase.Installing)
            return Task.CompletedTask;
        if (session is null)
        {
            lock (this._gate)
                this.State = null;
            this.Changed?.Invoke();
            return Task.CompletedTask;
        }
        return this.EndAsync(session, null);
    }

    /// <summary>
    /// Installs the bundle read by RAUC, as a release is installed; once installed it stays until the host boots the slot
    /// it wrote, and a failed installation deletes it
    /// </summary>
    /// <returns>A task that completes when the other slot holds the bundle, which runs after a restart</returns>
    /// <exception cref="InvalidOperationException">No bundle waits to be installed, or the system is updating</exception>
    public async Task InstallAsync()
    {
        string version;
        lock (this._gate)
        {
            if (this.State is not { Phase: UploadPhase.Ready } ready)
                throw new InvalidOperationException("no bundle waits to be installed");

            version = ready.Version ?? string.Empty;
            this.State = ready with { Phase = UploadPhase.Installing };
        }
        this.Changed?.Invoke();

        string bundle = Path.Combine(this._folder, BundleName);
        try
        {
            await this._update.InstallAsync(bundle, version);
            File.Move(bundle, Path.Combine(this._folder, InstalledName), true);
        }
        catch
        {
            File.Delete(bundle);
            throw;
        }
        finally
        {
            lock (this._gate)
            {
                this._session = null;
                this.State = null;
            }
            this.Changed?.Invoke();
        }
    }

    #endregion

    #region Internal methods

    /// <summary>
    /// Why a bundle is refused before it arrives
    /// </summary>
    /// <param name="size">The size of the bundle</param>
    /// <param name="free">The free space of the data partition</param>
    /// <returns>The refusal, or <see langword="null"/> when the bundle can arrive</returns>
    internal static UploadRefusal? Refusal(long size, long free) =>
        size <= 0 ? new UploadRefusal(UploadRefusalReason.Unverified)
        : size > MaxSize ? new UploadRefusal(UploadRefusalReason.TooLarge)
        : size > free - SpareSpace ? new UploadRefusal(UploadRefusalReason.NoSpace, null, free)
        : null;

    /// <summary>
    /// What becomes of the installed bundle when the panel starts: it stays while the host has still to boot the slot it
    /// wrote, it waits while the slot booted is on trial, and it goes once the slot booted is confirmed with no other
    /// slot to boot next, after the update or after the fallback from it
    /// </summary>
    /// <param name="slots">The slots</param>
    /// <returns>Whether the bundle stays, or <see langword="null"/> while the slot booted is on trial</returns>
    internal static bool? KeepsInstalled(SlotOverview slots) =>
        slots.BootedHealth != SlotHealth.Good ? null : slots.RestartPending;

    #endregion

    #region Protected methods

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!Directory.Exists(this._folder))
            return;

        string installed = Path.Combine(this._folder, InstalledName);
        bool keep = false;
        while (File.Exists(installed))
        {
            bool? decision;
            try
            {
                decision = KeepsInstalled(await this._image.SlotsAsync(stoppingToken));
            }
            catch (Exception error) when (error is HostCommandException or IOException or JsonException or KeyNotFoundException or InvalidOperationException)
            {
                // Without the slots, the installed bundle waits for the next start
                this._logger.LogWarning("the slots of Lux OS could not be read: {Error}", error.Message);
                decision = true;
            }
            if (decision is bool settled)
            {
                keep = settled;
                break;
            }
            await Task.Delay(s_trialPoll, stoppingToken);
        }
        lock (this._gate)
        {
            if (this.State is not null)
                return;
            foreach (string file in Directory.GetFiles(this._folder).Where(file => !keep || file != installed))
                File.Delete(file);
        }
    }

    #endregion

    #region Private methods

    /// <summary>
    /// Has RAUC read the complete bundle: one whose signature does not hold, or that is for another system, is refused and
    /// deleted; the others wait to be installed
    /// </summary>
    /// <param name="session">The session of the bundle</param>
    /// <returns>A task that completes when the bundle is read</returns>
    private async Task InspectAsync(UploadSession session)
    {
        string bundle = Path.Combine(this._folder, BundleName);
        lock (this._gate)
        {
            if (this._session != session || this.State is not { } state)
                return;
            File.Move(session.Path, bundle);
            this.State = state with { Phase = UploadPhase.Inspecting };
        }
        this.Changed?.Invoke();

        UploadRefusal? refusal = null;
        string? version = null;
        try
        {
            BundleInfo info = await this._image.InspectAsync(bundle, session.Ending);
            SlotOverview slots = await this._image.SlotsAsync(session.Ending);
            if (info.Compatible != slots.Compatible)
                refusal = new UploadRefusal(UploadRefusalReason.Incompatible, info.Compatible);
            else
                version = info.Version;
        }
        catch (OperationCanceledException) when (session.Ending.IsCancellationRequested)
        {
            return;
        }
        catch (HostCommandException error)
        {
            // RAUC tells what it did before the reason it stopped, which is its last line
            refusal = new UploadRefusal(UploadRefusalReason.Unverified, error.Error.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault());
        }
        catch (Exception error) when (error is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            refusal = new UploadRefusal(UploadRefusalReason.Unverified, error.Message);
        }

        lock (this._gate)
        {
            if (this._session != session || this.State is not { } state)
                return;
            if (refusal is not null)
            {
                this._session = null;
                File.Delete(bundle);
                this.State = state with { Phase = UploadPhase.Refused, Refusal = refusal };
            }
            else
            {
                this.State = state with { Phase = UploadPhase.Ready, Version = version };
            }
        }
        this.Changed?.Invoke();
    }

    /// <summary>
    /// Ends a session and deletes its bundle, unless another upload began meanwhile
    /// </summary>
    /// <param name="session">The session</param>
    /// <param name="next">The state after it</param>
    /// <returns>A task that completes when the bundle is deleted</returns>
    private async Task EndAsync(UploadSession session, UploadState? next)
    {
        await session.EndAsync();
        lock (this._gate)
        {
            if (this._session != session)
                return;
            this._session = null;
            File.Delete(session.Path);
            File.Delete(Path.Combine(this._folder, BundleName));
            this.State = next;
        }
        this.Changed?.Invoke();
    }

    #endregion

    #region Properties

    /// <summary>
    /// The upload of the last bundle, or <see langword="null"/> when there is none
    /// </summary>
    public UploadState? State { get; private set; }

    #endregion

    #region Events

    /// <summary>
    /// Raised as the bundle arrives, is read and installed
    /// </summary>
    public event Action? Changed;

    #endregion
}

/// <summary>
/// The upload of a bundle
/// </summary>
/// <param name="Phase">Where it is</param>
/// <param name="Name">The name of the file on the computer</param>
/// <param name="Size">Its size</param>
/// <param name="Received">The bytes arrived so far</param>
/// <param name="Version">The version the bundle declares, once RAUC read it</param>
/// <param name="Refusal">Why the bundle is refused, when it is</param>
public sealed record UploadState(UploadPhase Phase, string Name, long Size, long Received, string? Version, UploadRefusal? Refusal);

/// <summary>
/// Where the upload of a bundle is
/// </summary>
public enum UploadPhase
{
    /// <summary>
    /// The bundle arrives
    /// </summary>
    Receiving,

    /// <summary>
    /// RAUC reads the bundle and checks its signature
    /// </summary>
    Inspecting,

    /// <summary>
    /// The bundle waits to be installed
    /// </summary>
    Ready,

    /// <summary>
    /// The bundle was refused and deleted
    /// </summary>
    Refused,

    /// <summary>
    /// RAUC installs the bundle
    /// </summary>
    Installing,
}

/// <summary>
/// Why a bundle is refused
/// </summary>
/// <param name="Reason">The reason</param>
/// <param name="Detail">What RAUC said of the bundle, or the system the bundle is for</param>
/// <param name="Free">The free space of the data partition, for a bundle that does not fit</param>
public sealed record UploadRefusal(UploadRefusalReason Reason, string? Detail = null, long? Free = null);

/// <summary>
/// The reason a bundle is refused
/// </summary>
public enum UploadRefusalReason
{
    /// <summary>
    /// The bundle is larger than <see cref="BundleUpload.MaxSize"/>
    /// </summary>
    TooLarge,

    /// <summary>
    /// The bundle does not fit in the free space of the data partition with <see cref="BundleUpload.SpareSpace"/> left over
    /// </summary>
    NoSpace,

    /// <summary>
    /// The file is not a bundle, or its signature does not hold
    /// </summary>
    Unverified,

    /// <summary>
    /// The bundle is for another system
    /// </summary>
    Incompatible,

    /// <summary>
    /// The page could not send the rest of the bundle
    /// </summary>
    Interrupted,
}
