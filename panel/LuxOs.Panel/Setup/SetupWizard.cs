using LuxOs.Panel.Configuration;
using LuxOs.Panel.HostSystem;

namespace LuxOs.Panel.Setup;

/// <summary>
/// The first setup of the appliance, one for the whole panel: the step shown and the answers outlive the pages, so a
/// page that comes back, as after a change of the address of the appliance, finds the setup where it was. The name and
/// the network apply at their step; the rest applies at the end, task by task, and a failed task runs again from itself.
/// What the appliance runs decides the steps between them and the tasks
/// </summary>
public abstract class SetupWizard
{
    #region Fields

    /// <summary>
    /// The time zone of the appliance
    /// </summary>
    private readonly ApplianceTimeZone _timeZone;

    /// <summary>
    /// The tasks done before the user went back from a failed task, by key and subject: a new plan does not run them again
    /// </summary>
    private HashSet<(string Key, string? Subject)> _done = [];

    #endregion

    #region Constructor

    /// <summary>
    /// Creates the setup
    /// </summary>
    /// <param name="store">The configuration of the appliance</param>
    /// <param name="identity">The name and time zone of the host</param>
    /// <param name="timeZone">The time zone of the appliance</param>
    protected SetupWizard(ApplianceStore store, IHostIdentity identity, ApplianceTimeZone timeZone)
    {
        this.Store = store;
        this.Identity = identity;
        this._timeZone = timeZone;
        // After a restart of the panel the setup goes on with the name the appliance already took
        this.Answers.HostName = store.Current.HostName;
        this.Answers.Name = store.Current.Name;
    }

    #endregion

    #region Public methods

    /// <summary>
    /// Opens the next step
    /// </summary>
    public void Next()
    {
        this.Step = this.Steps[this.Steps.IndexOf(this.Step) + 1];
        this.Notify();
    }

    /// <summary>
    /// Opens the previous step; leaving the summary after a failed task drops the tasks, keeping in mind those done
    /// </summary>
    public void Back()
    {
        if (this.Tasks is not null && this.Finishing is not { IsCompleted: false })
        {
            this._done = this.Tasks.Where(task => task.State == SetupTaskState.Done).Select(task => (task.Key, task.Subject)).ToHashSet();
            this.Tasks = null;
        }
        this.Step = this.Steps[this.Steps.IndexOf(this.Step) - 1];
        this.Notify();
    }

    /// <summary>
    /// Gives the host the name typed and opens the next step
    /// </summary>
    /// <param name="hostName">The host name of the name typed</param>
    /// <returns>A task that completes when the host has the name</returns>
    public async Task ApplyNameAsync(string hostName)
    {
        await this.Identity.SetHostNameAsync(hostName, CancellationToken.None);
        await this.Store.UpdateAsync(settings => settings with { Name = this.Answers.Name, HostName = hostName });
        this.Answers.HostName = hostName;
        this.Next();
    }

    /// <summary>
    /// Applies the answers task by task, from the first task not yet done, and completes the setup; the tasks go on when
    /// the page that started them closes
    /// </summary>
    /// <param name="timeZone">The time zone of the browser</param>
    /// <returns>A task that completes when the setup is complete or a task failed</returns>
    public Task FinishAsync(string timeZone)
    {
        if (this.Tasks is null)
        {
            this.Tasks = this.PlanTasks(timeZone);
            foreach (SetupTask task in this.Tasks.Where(task => this._done.Contains((task.Key, task.Subject))))
                task.State = SetupTaskState.Done;
        }
        this.Finishing = Task.Run(this.RunTasksAsync);
        return this.Finishing;
    }

    #endregion

    #region Protected methods

    /// <summary>
    /// The tasks that apply the answers, in order
    /// </summary>
    /// <param name="timeZone">The time zone of the browser</param>
    /// <returns>The tasks</returns>
    protected abstract List<SetupTask> PlanTasks(string timeZone);

    /// <summary>
    /// The task that gives the appliance its time zone
    /// </summary>
    /// <param name="timeZone">The time zone</param>
    /// <returns>The task</returns>
    protected SetupTask TimeZoneTask(string timeZone) =>
        new SetupTask("timeZone", timeZone, () => this._timeZone.SetAsync(timeZone, CancellationToken.None));

    /// <summary>
    /// The task that completes the setup
    /// </summary>
    /// <returns>The task</returns>
    protected SetupTask CompleteTask() =>
        new SetupTask("complete", null, () => this.Store.UpdateAsync(settings => settings with { SetupComplete = true }));

    /// <summary>
    /// Tells the pages that the setup changed
    /// </summary>
    protected void Notify() => this.Changed?.Invoke();

    #endregion

    #region Private methods

    /// <summary>
    /// Runs the tasks not yet done, in order, and stops at the first that fails
    /// </summary>
    /// <returns>A task that completes when every task is done or one failed</returns>
    private async Task RunTasksAsync()
    {
        foreach (SetupTask task in this.Tasks!.Where(task => task.State != SetupTaskState.Done))
        {
            task.State = SetupTaskState.Running;
            task.Error = null;
            this.Notify();
            try
            {
                await task.Run();
                task.State = SetupTaskState.Done;
            }
            catch (Exception error)
            {
                task.State = SetupTaskState.Failed;
                task.Error = error.Message;
                this.Notify();
                return;
            }
            this.Notify();
        }
    }

    #endregion

    #region Properties

    /// <summary>
    /// The steps the answers lead through, in order
    /// </summary>
    public abstract List<SetupStep> Steps { get; }

    /// <summary>
    /// Whether the setup installs services, rather than only setting up those the appliance has
    /// </summary>
    public abstract bool InstallsServices { get; }

    /// <summary>
    /// The step shown
    /// </summary>
    public SetupStep Step { get; private set; } = SetupStep.Name;

    /// <summary>
    /// The answers so far
    /// </summary>
    public SetupAnswers Answers { get; } = new SetupAnswers();

    /// <summary>
    /// The tasks of the end of the setup, once started
    /// </summary>
    public IReadOnlyList<SetupTask>? Tasks { get; private set; }

    /// <summary>
    /// The run of the tasks, once started
    /// </summary>
    public Task? Finishing { get; private set; }

    /// <summary>
    /// The configuration of the appliance
    /// </summary>
    protected ApplianceStore Store { get; }

    /// <summary>
    /// The name and time zone of the host
    /// </summary>
    protected IHostIdentity Identity { get; }

    #endregion

    #region Events

    /// <summary>
    /// Raised when the step, the answers applied or the tasks change
    /// </summary>
    public event Action? Changed;

    #endregion
}

/// <summary>
/// A step of the first setup
/// </summary>
public enum SetupStep
{
    /// <summary>
    /// The name of the appliance
    /// </summary>
    Name,

    /// <summary>
    /// The network
    /// </summary>
    Network,

    /// <summary>
    /// A new configuration or one restored from a backup
    /// </summary>
    Start,

    /// <summary>
    /// The services to install
    /// </summary>
    Services,

    /// <summary>
    /// Where the music comes from
    /// </summary>
    Music,

    /// <summary>
    /// The graphics card of LuxDSP
    /// </summary>
    Graphics,

    /// <summary>
    /// The sound card of the board
    /// </summary>
    SoundCard,

    /// <summary>
    /// The summary, which applies the rest
    /// </summary>
    Summary,
}

/// <summary>
/// A task of the end of the first setup
/// </summary>
/// <param name="key">Its key among the texts</param>
/// <param name="subject">What it acts on, shown with it</param>
/// <param name="run">The work</param>
public sealed class SetupTask(string key, string? subject, Func<Task> run)
{
    #region Constants

    /// <summary>
    /// The key of the task that restarts the host, the last one of a setup that needs it
    /// </summary>
    public const string Restart = "restart";

    #endregion

    #region Properties

    /// <summary>
    /// The key of the task among the texts
    /// </summary>
    public string Key { get; } = key;

    /// <summary>
    /// What the task acts on
    /// </summary>
    public string? Subject { get; } = subject;

    /// <summary>
    /// The work
    /// </summary>
    public Func<Task> Run { get; } = run;

    /// <summary>
    /// Where the task is
    /// </summary>
    public SetupTaskState State { get; set; }

    /// <summary>
    /// Why the task failed
    /// </summary>
    public string? Error { get; set; }

    #endregion
}

/// <summary>
/// Where a task of the end of the setup is
/// </summary>
public enum SetupTaskState
{
    /// <summary>
    /// Not started
    /// </summary>
    Pending,

    /// <summary>
    /// Running
    /// </summary>
    Running,

    /// <summary>
    /// Done
    /// </summary>
    Done,

    /// <summary>
    /// Failed
    /// </summary>
    Failed,
}
