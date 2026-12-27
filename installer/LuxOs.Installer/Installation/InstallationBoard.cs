using LuxOs.Installer.Disks;
using LuxOs.Installer.Machine;

namespace LuxOs.Installer.Installation;

/// <summary>
/// The installation of the stick, one at a time, as every page sees it: the disk, the step running and its share,
/// the overall percentage, the outcome
/// </summary>
public sealed class InstallationBoard : IInstallProgress
{
    #region Static fields

    /// <summary>
    /// The weight of each step in the overall percentage, about the time it takes
    /// </summary>
    private static readonly Dictionary<InstallStep, double> s_weights = new Dictionary<InstallStep, double>
    {
        [InstallStep.Prepare] = 1,
        [InstallStep.Partition] = 2,
        [InstallStep.Format] = 5,
        [InstallStep.WriteSystem] = 40,
        [InstallStep.VerifySystem] = 40,
        [InstallStep.Bootloader] = 10,
        [InstallStep.Network] = 2,
    };

    #endregion

    #region Fields

    /// <summary>
    /// The installer
    /// </summary>
    private readonly IInstaller _installer;

    /// <summary>
    /// The machine
    /// </summary>
    private readonly IMachine _machine;

    /// <summary>
    /// The log of the installations
    /// </summary>
    private readonly ILogger<InstallationBoard> _logger;

    /// <summary>
    /// Guards the start of an installation
    /// </summary>
    private readonly Lock _lock = new Lock();

    #endregion

    #region Constructor

    /// <summary>
    /// Creates the board
    /// </summary>
    /// <param name="installer">The installer</param>
    /// <param name="machine">The machine</param>
    /// <param name="logger">The log of the installations</param>
    public InstallationBoard(IInstaller installer, IMachine machine, ILogger<InstallationBoard> logger)
    {
        this._installer = installer;
        this._machine = machine;
        this._logger = logger;
    }

    #endregion

    #region Events

    /// <summary>
    /// Raised when the state, the step or the whole percentage changes
    /// </summary>
    public event Action? Changed;

    #endregion

    #region Public methods

    /// <summary>
    /// Starts installing Lux OS on a disk; the installation runs on its own and the board follows it
    /// </summary>
    /// <param name="disk">The disk, which is wiped</param>
    public void Start(Disk disk)
    {
        lock (this._lock)
        {
            if (this.State != InstallState.Choosing)
                throw new InvalidOperationException("An installation has already been run");
            this.State = InstallState.Installing;
            this.Disk = disk;
            this.Step = InstallStep.Prepare;
            this.StepShare = 0;
            this.Error = null;
        }
        this.Changed?.Invoke();
        _ = Task.Run(this.InstallAsync);
    }

    /// <summary>
    /// Goes back to the choice of the disk after a failure
    /// </summary>
    public void Dismiss()
    {
        lock (this._lock)
        {
            if (this.State == InstallState.Failed)
                this.State = InstallState.Choosing;
        }
        this.Changed?.Invoke();
    }

    /// <summary>
    /// Restarts the machine after the installation
    /// </summary>
    /// <param name="cancellationToken">Stops the request</param>
    /// <returns>A task that completes when the restart is under way</returns>
    public async Task RestartAsync(CancellationToken cancellationToken)
    {
        this.State = InstallState.Restarting;
        this.Changed?.Invoke();
        try
        {
            await this._machine.RestartAsync(cancellationToken);
        }
        catch
        {
            this.State = InstallState.Installed;
            this.Changed?.Invoke();
            throw;
        }
    }

    /// <inheritdoc />
    public void Report(InstallStep step, double share)
    {
        int percent = (int)this.Percent;
        bool moved = step != this.Step;
        this.Step = step;
        this.StepShare = Math.Clamp(share, 0, 1);
        if (moved || (int)this.Percent != percent)
            this.Changed?.Invoke();
    }

    /// <summary>
    /// Where a step is
    /// </summary>
    /// <param name="step">The step</param>
    /// <returns>Its state</returns>
    public StepState StateOf(InstallStep step) => this.State switch
    {
        InstallState.Choosing => StepState.Waiting,
        InstallState.Installed or InstallState.Restarting => StepState.Done,
        _ when step < this.Step => StepState.Done,
        _ when step > this.Step => StepState.Waiting,
        InstallState.Failed => StepState.Failed,
        _ => StepState.Running,
    };

    #endregion

    #region Private methods

    /// <summary>
    /// Runs the installation and keeps its outcome
    /// </summary>
    /// <returns>A task that completes when the installation ended</returns>
    private async Task InstallAsync()
    {
        try
        {
            await this._installer.InstallAsync(this.Disk!, this, CancellationToken.None);
            this.State = InstallState.Installed;
        }
        catch (Exception error)
        {
            this._logger.LogError(error, "The installation on {Disk} failed at {Step}", this.Disk!.Path, this.Step);
            this.Error = error.Message;
            this.State = InstallState.Failed;
        }
        this.Changed?.Invoke();
    }

    #endregion

    #region Properties

    /// <summary>
    /// Where the installer is
    /// </summary>
    public InstallState State { get; private set; } = InstallState.Choosing;

    /// <summary>
    /// The disk of the installation, once one started
    /// </summary>
    public Disk? Disk { get; private set; }

    /// <summary>
    /// The step running, or the one that failed
    /// </summary>
    public InstallStep Step { get; private set; }

    /// <summary>
    /// The share of <see cref="Step"/> done, 0 to 1
    /// </summary>
    public double StepShare { get; private set; }

    /// <summary>
    /// The share of the whole installation done, 0 to 100
    /// </summary>
    public double Percent => this.State is InstallState.Installed or InstallState.Restarting
        ? 100
        : 100 * (s_weights.Where(weight => weight.Key < this.Step).Sum(weight => weight.Value) + s_weights[this.Step] * this.StepShare) / s_weights.Values.Sum();

    /// <summary>
    /// Why the installation failed
    /// </summary>
    public string? Error { get; private set; }

    #endregion
}
