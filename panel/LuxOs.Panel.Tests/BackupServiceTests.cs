using LuxHPA.Web.Hosting;
using LuxOs.Panel.Alerts;
using LuxOs.Panel.Backup;
using LuxOs.Panel.Catalog;
using LuxOs.Panel.Configuration;
using LuxOs.Panel.Containers;
using LuxOs.Panel.Development;
using LuxOs.Panel.Operations;
using LuxOs.Panel.Player;
using LuxOs.Panel.Releases;
using LuxOs.Panel.Setup;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace LuxOs.Panel.Tests;

/// <summary>
/// A backup leaves running the services it stopped and no file of a backup that failed, whatever ends it
/// </summary>
public sealed class BackupServiceTests : IDisposable
{
    #region Fields

    /// <summary>
    /// The data of the appliance, in a folder of the test that also holds the backups
    /// </summary>
    private readonly string _folder = Directory.CreateTempSubdirectory("lux-backup-service-").FullName;

    /// <summary>
    /// The Docker Engine
    /// </summary>
    private readonly FakeDocker _engine = new FakeDocker();

    /// <summary>
    /// The services of the panel
    /// </summary>
    private readonly ServiceProvider _panel;

    #endregion

    #region Constructor

    /// <summary>
    /// Builds a panel on the engine, with LMS and LuxDSP that run
    /// </summary>
    public BackupServiceTests()
    {
        this._engine.Add("lms", "running", nameof(ServiceId.Lms));
        this._engine.Add("luxdsp", "running", nameof(ServiceId.LuxDsp));

        HttpClient http = new HttpClient();
        ServiceCollection services = new ServiceCollection();
        services.AddLogging();
        services.Configure<PanelOptions>(options =>
        {
            options.DataRoot = Path.Combine(this._folder, "data");
            options.DockerEndpoint = this._engine.Endpoint;
        });
        HostStandIns.Add(services);
        services.AddSingleton<IHostApplicationLifetime, NoLifetime>();
        services.AddSingleton<IUnitManager, UnmanagedUnits>();
        services.AddSingleton<ApplianceStore>();
        services.AddSingleton<ServiceCatalog>();
        services.AddSingleton<DockerHost>();
        services.AddSingleton<ContainerServices>();
        services.AddSingleton<PanelUpdate>();
        services.AddSingleton(provider => ActivatorUtilities.CreateInstance<LuxPlayerInstaller>(provider, http));
        services.AddSingleton(new LuxSuite([]));
        services.AddSingleton(new GitHubReleases(http));
        services.AddSingleton(new ImageRegistry(http));
        services.AddSingleton<LuxReleases>();
        services.AddSingleton<LuxDspClient>();
        services.AddSingleton<ServiceBoard>();
        services.AddSingleton<ServiceOperations>();
        services.AddSingleton<AlertBoard>();
        services.AddSingleton<BackupSelection>();
        services.AddSingleton<BackupService>();
        this._panel = services.BuildServiceProvider();
        Directory.CreateDirectory(Path.Combine(this._folder, "data"));
        this.Backups.Save(BackupSettings.Initial with { Destination = new BackupDestination(BackupDestinationKind.Archive, ArchiveName: "vault") });
    }

    #endregion

    #region Public methods

    /// <inheritdoc />
    public void Dispose()
    {
        this._panel.Dispose();
        this._engine.Dispose();
        Directory.Delete(this._folder, true);
    }

    [Fact]
    public async Task ServicesStopForTheBackupAndStartAgain()
    {
        await this.Backups.RunAsync();

        Assert.Equal(["lms", "luxdsp"], this._engine.Stopped);
        this.AllRun();
        Assert.EndsWith(".tar.zst", Assert.Single(Directory.GetFiles(Path.Combine(this._folder, "backups"))));
    }

    /// <summary>
    /// The data that cannot be read ends the backup: its file goes, and the services start again
    /// </summary>
    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task FailedBackupLeavesNoFile()
    {
        string unreadable = Path.Combine(this._folder, "data", "unreadable");
        await File.WriteAllTextAsync(unreadable, "x");
        File.SetUnixFileMode(unreadable, UnixFileMode.None);

        await Assert.ThrowsAnyAsync<Exception>(this.Backups.RunAsync);

        this.AllRun();
        Assert.Empty(Directory.GetFiles(Path.Combine(this._folder, "backups")));
    }

    /// <summary>
    /// A destination that takes a file is left as it was, and one in read only is told apart
    /// </summary>
    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task ADestinationIsWrittenBeforeItIsSaved()
    {
        BackupDestination destination = this.Backups.Settings.Destination!;
        string backups = Path.Combine(this._folder, "backups");
        await this.Backups.CheckAsync(destination, CancellationToken.None);
        Assert.Empty(Directory.GetFiles(backups));

        File.SetUnixFileMode(backups, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        await Assert.ThrowsAsync<DestinationNotWritableException>(
            () => this.Backups.CheckAsync(destination, CancellationToken.None));
        File.SetUnixFileMode(backups, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    /// <summary>
    /// A service that does not start leaves the others to start, and starts once it can, also from a panel that starts
    /// after a power cut
    /// </summary>
    [Fact]
    public async Task ServiceLeftStoppedStartsWithThePanel()
    {
        this._engine.Refuses = container => container.Name == "luxdsp";
        await this.Backups.RunAsync();
        Assert.Equal(["running", "exited"], this._engine.Containers.Select(container => container.Status));

        this._engine.Refuses = _ => false;
        await this.Backups.StartAsync(CancellationToken.None);
        for (int tries = 0; tries < 100 && this._engine.Containers.Any(container => container.Status != "running"); tries++)
            await Task.Delay(50);
        await this.Backups.StopAsync(CancellationToken.None);

        this.AllRun();
    }

    [Fact]
    public async Task NoOperationRunsNextToABackup()
    {
        TaskCompletionSource operation = new TaskCompletionSource();
        Task running = this._panel.GetRequiredService<ServiceOperations>().ExclusiveAsync(() => operation.Task);

        await Assert.ThrowsAsync<InvalidOperationException>(this.Backups.RunAsync);

        Assert.Empty(this._engine.Stopped);
        operation.SetResult();
        await running;
    }

    #endregion

    #region Private methods

    /// <summary>
    /// Checks that every service runs and none is left to start
    /// </summary>
    private void AllRun()
    {
        Assert.All(this._engine.Containers, container => Assert.Equal("running", container.Status));
        Assert.Empty(DataFile.Read<List<ServiceId>>(Path.Combine(this._folder, "data", "panel", BackupSelection.StoppedFile), []));
    }

    #endregion

    #region Properties

    /// <summary>
    /// The backups
    /// </summary>
    private BackupService Backups => this._panel.GetRequiredService<BackupService>();

    #endregion

    #region Nested types

    /// <summary>
    /// The life of a panel that does not stop
    /// </summary>
    private sealed class NoLifetime : IHostApplicationLifetime
    {
        /// <inheritdoc />
        public CancellationToken ApplicationStarted => CancellationToken.None;

        /// <inheritdoc />
        public CancellationToken ApplicationStopping => CancellationToken.None;

        /// <inheritdoc />
        public CancellationToken ApplicationStopped => CancellationToken.None;

        /// <inheritdoc />
        public void StopApplication()
        {
        }
    }

    #endregion
}
