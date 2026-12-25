using LuxOs.Panel.Configuration;
using LuxOs.Panel.Setup;
using LuxOs.Panel.Sound;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace LuxOs.Panel.Tests;

/// <summary>
/// The setup of an appliance that runs LuxPlayer alone, on the sample board
/// </summary>
public sealed class PlayerSetupTests : IDisposable
{
    #region Fields

    /// <summary>
    /// The data root
    /// </summary>
    private readonly string _folder = Directory.CreateTempSubdirectory("setup").FullName;

    /// <summary>
    /// The services of the panel
    /// </summary>
    private readonly IHost _host;

    /// <summary>
    /// The setup
    /// </summary>
    private readonly SetupWizard _wizard;

    #endregion

    #region Constructor

    /// <summary>
    /// Creates the setup
    /// </summary>
    public PlayerSetupTests()
    {
        HostApplicationBuilder builder = Host.CreateApplicationBuilder();
        builder.Services.Configure<PanelOptions>(options =>
        {
            options.DataRoot = this._folder;
            options.PlayerOnly = true;
        });
        PanelServices.Add(builder.Services, true, true);
        this._host = builder.Build();
        this._wizard = this._host.Services.GetRequiredService<SetupWizard>();
    }

    #endregion

    #region Public methods

    /// <summary>
    /// The setup sets the card chosen, completes and restarts last
    /// </summary>
    /// <returns>A task that completes with the test</returns>
    [Fact]
    public async Task ChangedCardRestartsLast()
    {
        SoundCards cards = this._host.Services.GetRequiredService<SoundCards>();
        SoundCardState state = await cards.ReadAsync(CancellationToken.None);
        this._wizard.Answers.SoundCardAtStart = state.Current;
        this._wizard.Answers.SoundCard = state.Proposed;

        await this._wizard.FinishAsync(TimeZoneInfo.Local.Id);

        Assert.Equal([SetupStep.Name, SetupStep.Network, SetupStep.SoundCard, SetupStep.Summary], this._wizard.Steps);
        Assert.Equal(["timeZone", "soundCard", "complete", "restart"], this._wizard.Tasks!.Select(task => task.Key));
        Assert.All(this._wizard.Tasks!, task => Assert.Equal(SetupTaskState.Done, task.State));
        Assert.Equal("HiFiBerry Digi2 Pro", (await cards.ReadAsync(CancellationToken.None)).Current.Card?.Title);
        Assert.True(this._host.Services.GetRequiredService<ApplianceStore>().Current.SetupComplete);
    }

    /// <summary>
    /// The setup that leaves the output as it was does not restart
    /// </summary>
    /// <returns>A task that completes with the test</returns>
    [Fact]
    public async Task SameOutputDoesNotRestart()
    {
        this._wizard.Answers.SoundCardAtStart = SoundChoice.None;
        this._wizard.Answers.SoundCard = SoundChoice.None;

        await this._wizard.FinishAsync(TimeZoneInfo.Local.Id);

        Assert.DoesNotContain(this._wizard.Tasks!, task => task.Key == SetupTask.Restart);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        this._host.Dispose();
        Directory.Delete(this._folder, true);
    }

    #endregion
}
