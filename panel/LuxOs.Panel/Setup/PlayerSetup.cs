using LuxOs.Panel.Configuration;
using LuxOs.Panel.HostSystem;
using LuxOs.Panel.Sound;
using LuxOs.Panel.SystemImage;

namespace LuxOs.Panel.Setup;

/// <summary>
/// The setup of an appliance that runs LuxPlayer alone, on a board with its sound card; it ends with a restart when the
/// card changed
/// </summary>
/// <param name="store">The configuration of the appliance</param>
/// <param name="identity">The name and time zone of the host</param>
/// <param name="timeZone">The time zone of the appliance</param>
/// <param name="cards">The sound card</param>
/// <param name="system">Lux OS, which restarts the host</param>
public sealed class PlayerSetup(ApplianceStore store, IHostIdentity identity, ApplianceTimeZone timeZone, SoundCards cards, SystemUpdate system)
    : SetupWizard(store, identity, timeZone)
{
    #region Protected methods

    /// <inheritdoc />
    protected override List<SetupTask> PlanTasks(string timeZone)
    {
        List<SetupTask> tasks = [this.TimeZoneTask(timeZone)];
        if (this.Answers.SoundCard is SoundChoice choice)
            tasks.Add(new SetupTask("soundCard", choice.Card?.Title ?? choice.Lines, () => cards.SetAsync(choice, CancellationToken.None)));
        tasks.Add(this.CompleteTask());
        if (this.Answers.SoundCard != this.Answers.SoundCardAtStart)
            tasks.Add(new SetupTask(SetupTask.Restart, null, system.RebootAsync));
        return tasks;
    }

    #endregion

    #region Properties

    /// <inheritdoc />
    public override List<SetupStep> Steps => [SetupStep.Name, SetupStep.Network, SetupStep.SoundCard, SetupStep.Summary];

    /// <inheritdoc />
    public override bool InstallsServices => false;

    #endregion
}
