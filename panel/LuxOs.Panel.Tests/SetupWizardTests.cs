using LuxHPA.Web.Hosting;
using LuxOs.Panel.Backup;
using LuxOs.Panel.Catalog;
using LuxOs.Panel.Configuration;
using LuxOs.Panel.Graphics;
using LuxOs.Panel.Operations;
using LuxOs.Panel.Player;
using LuxOs.Panel.Setup;
using LuxOs.Panel.Sound;
using LuxOs.Panel.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace LuxOs.Panel.Tests;

/// <summary>
/// The first setup on the sample PC and the sample Raspberry Pi: its steps, its restart and the restore of a backup made
/// on the other machine
/// </summary>
public sealed class SetupWizardTests : IDisposable
{
    #region Fields

    /// <summary>
    /// The folder of the test, with the data and next to it the backups
    /// </summary>
    private readonly string _folder = Directory.CreateTempSubdirectory("lux-setup-").FullName;

    /// <summary>
    /// The Docker Engine
    /// </summary>
    private readonly FakeDocker _engine = new FakeDocker();

    /// <summary>
    /// The services of the panel, once built
    /// </summary>
    private IHost? _host;

    #endregion

    #region Public methods

    /// <inheritdoc />
    public void Dispose()
    {
        this._host?.Dispose();
        this._engine.Dispose();
        Directory.Delete(this._folder, true);
    }

    /// <summary>
    /// The services and the machine decide the steps
    /// </summary>
    /// <param name="raspberryPi">Whether the machine is a Raspberry Pi</param>
    /// <param name="services">The services chosen</param>
    /// <param name="expected">The steps between the choice of the services and the summary</param>
    /// <returns>A task that completes with the test</returns>
    [Theory]
    [InlineData(false, new[] { ServiceId.LuxPlayer }, new SetupStep[0])]
    [InlineData(true, new[] { ServiceId.LuxPlayer }, new[] { SetupStep.SoundCard })]
    [InlineData(true, new[] { ServiceId.LuxDsp }, new SetupStep[0])]
    [InlineData(false, new[] { ServiceId.LuxDsp }, new[] { SetupStep.Graphics })]
    [InlineData(true, new[] { ServiceId.Lms }, new[] { SetupStep.Music })]
    [InlineData(false, new[] { ServiceId.LuxDsp, ServiceId.LuxPlayer, ServiceId.Roon }, new[] { SetupStep.Music, SetupStep.Graphics })]
    [InlineData(true, new[] { ServiceId.LuxDsp, ServiceId.LuxPlayer, ServiceId.Lms }, new[] { SetupStep.Music, SetupStep.SoundCard })]
    public async Task StepsFollowTheServicesAndTheMachine(bool raspberryPi, ServiceId[] services, SetupStep[] expected)
    {
        SetupWizard wizard = await this.WizardAsync(raspberryPi);

        wizard.Answers.Services.UnionWith(services);

        Assert.Equal([SetupStep.Name, SetupStep.Network, SetupStep.Start, SetupStep.Services, .. expected, SetupStep.Summary], wizard.Steps);
    }

    /// <summary>
    /// The setup sets the card chosen after the services are installed, completes and restarts last
    /// </summary>
    /// <returns>A task that completes with the test</returns>
    [Fact]
    public async Task ChangedCardRestartsLast()
    {
        SetupWizard wizard = await this.WizardAsync(true);
        SoundCards cards = this._host!.Services.GetRequiredService<SoundCards>();
        SoundCardState state = await cards.ReadAsync(CancellationToken.None);
        this.InstallPlayer("data");
        wizard.Answers.Services.Add(ServiceId.LuxPlayer);
        wizard.Answers.SoundCardAtStart = state.Current;
        wizard.Answers.SoundCard = state.Proposed;

        await wizard.FinishAsync(TimeZoneInfo.Local.Id);

        Assert.Equal(["timeZone", "install", "soundCard", "complete", "restart"], wizard.Tasks!.Select(task => task.Key));
        Assert.All(wizard.Tasks!, task => Assert.Equal(SetupTaskState.Done, task.State));
        Assert.Equal("HiFiBerry Digi2 Pro", (await cards.ReadAsync(CancellationToken.None)).Current.Card?.Title);
        Assert.True(this.Settings.SetupComplete);
    }

    /// <summary>
    /// The setup that leaves the output as it was does not restart
    /// </summary>
    /// <returns>A task that completes with the test</returns>
    [Fact]
    public async Task SameOutputDoesNotRestart()
    {
        SetupWizard wizard = await this.WizardAsync(true);
        this.InstallPlayer("data");
        wizard.Answers.Services.Add(ServiceId.LuxPlayer);
        wizard.Answers.SoundCardAtStart = SoundChoice.None;
        wizard.Answers.SoundCard = SoundChoice.None;

        await wizard.FinishAsync(TimeZoneInfo.Local.Id);

        Assert.DoesNotContain(wizard.Tasks!, task => task.Key == SetupTask.Restart);
    }

    /// <summary>
    /// A card chosen for a LuxPlayer then left out changes nothing
    /// </summary>
    /// <returns>A task that completes with the test</returns>
    [Fact]
    public async Task CardWithoutLuxPlayerIsLeftOut()
    {
        SetupWizard wizard = await this.WizardAsync(true);
        wizard.Answers.SoundCardAtStart = SoundChoice.None;
        wizard.Answers.SoundCard = SoundChoice.Hdmi;

        await wizard.FinishAsync(TimeZoneInfo.Local.Id);

        Assert.Equal(["timeZone", "complete"], wizard.Tasks!.Select(task => task.Key));
    }

    /// <summary>
    /// A PC restored on a Raspberry Pi leaves Roon Server, the graphics card and the archive of the backups behind, puts its
    /// share back in place, installs LuxPlayer again and asks for the sound card
    /// </summary>
    /// <returns>A task that completes with the test</returns>
    [Fact]
    public async Task PcRestoresOnARaspberryPi()
    {
        MusicLocation share = new MusicLocation(MusicLocationKind.Share, "nas:/music", "/srv/music/nas", null, ShareProtocol.Nfs, "nas", "/music");
        BackupSettings backups = new BackupSettings(new BackupDestination(BackupDestinationKind.Archive, ArchiveName: "vault"), new BackupSchedule(BackupFrequency.Daily, DayOfWeek.Monday, 5), 9, null, null);
        SetupWizard wizard = await this.RestoreAsync(true, ApplianceSettings.Initial with
        {
            SetupComplete = true,
            HostName = "lux-studio",
            Services = [ServiceId.LuxDsp, ServiceId.LuxPlayer, ServiceId.Roon],
            Graphics = new GraphicsAssignment("NVIDIA GeForce RTX 3060", "nvidia.com/gpu=0", null, null),
            Music = [new MusicLocation(MusicLocationKind.Archive, "music", "/srv/music/music"), share],
        }, backups);

        Assert.Equal([ServiceId.LuxDsp, ServiceId.LuxPlayer], wizard.Answers.Services);
        Assert.Equal([SetupStep.Name, SetupStep.Network, SetupStep.Start, SetupStep.SoundCard, SetupStep.Summary], wizard.Steps);
        Assert.Equal([ServiceId.Roon], wizard.Answers.UnavailableServices);
        Assert.Equal([share], wizard.Answers.RestoredMusic);
        Assert.Equal([ServiceId.LuxDsp, ServiceId.LuxPlayer], this.Settings.Services);
        Assert.Null(this.Settings.Graphics);
        Assert.False(this.Settings.SetupComplete);
        Assert.Equal(backups with { Destination = null, LastRun = wizard.Answers.Restored!.Created }, this._host!.Services.GetRequiredService<BackupService>().Settings);
        Assert.Null(await this._host.Services.GetRequiredService<LuxPlayerInstaller>().InstalledVersionAsync(CancellationToken.None));
    }

    /// <summary>
    /// A Raspberry Pi restored on a PC leaves its sound card behind
    /// </summary>
    /// <returns>A task that completes with the test</returns>
    [Fact]
    public async Task RaspberryPiRestoresOnAPc()
    {
        SetupWizard wizard = await this.RestoreAsync(false, ApplianceSettings.Initial with
        {
            SetupComplete = true,
            HostName = "lux-studio",
            Services = [ServiceId.LuxPlayer, ServiceId.Lms],
            Music = [new MusicLocation(MusicLocationKind.SystemFolder, "SystemFolder", "/srv/music/system-disk")],
            SoundCard = "HiFiBerry Digi2 Pro",
        }, BackupSettings.Initial);

        Assert.Equal([ServiceId.LuxPlayer, ServiceId.Lms], wizard.Answers.Services);
        Assert.Equal([SetupStep.Name, SetupStep.Network, SetupStep.Start, SetupStep.Summary], wizard.Steps);
        Assert.Null(this.Settings.SoundCard);
    }

    #endregion

    #region Private methods

    /// <summary>
    /// The setup of a sample machine, with its graphics cards known as when its page is open
    /// </summary>
    /// <param name="raspberryPi">Whether the machine is a Raspberry Pi</param>
    /// <returns>The setup</returns>
    private async Task<SetupWizard> WizardAsync(bool raspberryPi)
    {
        HostApplicationBuilder builder = Host.CreateApplicationBuilder();
        builder.Services.Configure<PanelOptions>(options =>
        {
            options.DataRoot = Directory.CreateDirectory(Path.Combine(this._folder, "data")).FullName;
            options.DockerEndpoint = this._engine.Endpoint;
            options.SampleRaspberryPi = raspberryPi;
        });
        PanelServices.Add(builder.Services, true);
        builder.Services.AddSingleton<IUnitManager, UnmanagedUnits>();
        this._host = builder.Build();
        SetupWizard wizard = this._host.Services.GetRequiredService<SetupWizard>();
        await wizard.ReadGraphicsAsync();
        return wizard;
    }

    /// <summary>
    /// Puts LuxPlayer in the folder of some data
    /// </summary>
    /// <param name="data">The folder of the data, in the one of the test</param>
    private void InstallPlayer(string data)
    {
        string folder = Directory.CreateDirectory(Path.Combine(this._folder, data, "luxplayer")).FullName;
        File.WriteAllText(Path.Combine(folder, "luxplayer"), "program");
        File.WriteAllText(Path.Combine(folder, "version"), "0.4.1");
    }

    /// <summary>
    /// Restores on a sample machine a backup of an appliance with LuxPlayer, through the step that chooses it
    /// </summary>
    /// <param name="raspberryPi">Whether the machine is a Raspberry Pi</param>
    /// <param name="settings">The configuration in the backup</param>
    /// <param name="backupSettings">The settings of the backups in it</param>
    /// <returns>The setup after the restore</returns>
    private async Task<SetupWizard> RestoreAsync(bool raspberryPi, ApplianceSettings settings, BackupSettings backupSettings)
    {
        const string source = "source";
        this.InstallPlayer(source);
        DataFile.Write(Path.Combine(this._folder, source, ApplianceStore.FileName), settings);
        DataFile.Write(Path.Combine(this._folder, source, "panel", "backup.json"), backupSettings);
        BackupManifest manifest = new BackupManifest(settings.HostName!, ServiceBoard.PanelVersion, new DateTimeOffset(2026, 12, 20, 3, 0, 0, TimeSpan.Zero));
        string backups = Directory.CreateDirectory(Path.Combine(this._folder, "backups")).FullName;
        await using (FileStream output = File.Create(Path.Combine(backups, BackupFile.NameFor(manifest.HostName, manifest.Created))))
            await BackupArchive.WriteAsync(output, manifest, Path.Combine(this._folder, source), CancellationToken.None);

        SetupWizard wizard = await this.WizardAsync(raspberryPi);
        while (wizard.Step != SetupStep.Start)
            wizard.Next();
        BackupDestination destination = new BackupDestination(BackupDestinationKind.Usb, VolumeUuid: "6A3B-1F20");
        BackupFile file = Assert.Single(await this._host!.Services.GetRequiredService<BackupRestore>().FindAsync(destination, CancellationToken.None));
        await wizard.RestoreAsync(destination, file);
        return wizard;
    }

    #endregion

    #region Properties

    /// <summary>
    /// The configuration of the appliance
    /// </summary>
    private ApplianceSettings Settings => this._host!.Services.GetRequiredService<ApplianceStore>().Current;

    #endregion
}
