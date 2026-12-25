using Docker.DotNet;
using Docker.DotNet.Models;
using LuxOs.Panel.Configuration;
using LuxOs.Panel.Containers;
using Microsoft.Extensions.Options;

namespace LuxOs.Panel.Tests;

/// <summary>
/// The replacement of a container leaves one container that runs, whatever stops it
/// </summary>
public sealed class ContainerReplacementTests : IDisposable
{
    #region Fields

    /// <summary>
    /// The Docker Engine
    /// </summary>
    private readonly FakeDocker _engine = new FakeDocker();

    /// <summary>
    /// The client of the engine
    /// </summary>
    private readonly DockerHost _docker;

    /// <summary>
    /// The services
    /// </summary>
    private readonly ContainerServices _services;

    #endregion

    #region Constructor

    /// <summary>
    /// Connects the services to the engine
    /// </summary>
    public ContainerReplacementTests()
    {
        this._docker = new DockerHost(Options.Create(new PanelOptions { DockerEndpoint = this._engine.Endpoint }));
        this._services = new ContainerServices(this._docker);
    }

    #endregion

    #region Public methods

    /// <inheritdoc />
    public void Dispose()
    {
        this._docker.Dispose();
        this._engine.Dispose();
    }

    [Fact]
    public async Task NewContainerTakesThePlaceOfTheOldOne()
    {
        FakeContainer old = this._engine.Add("lms", "running");

        await this._services.ReplaceAsync("lms", new CreateContainerParameters { Name = "lms" }, CancellationToken.None);

        this.OnlyRunning(container => container.Id != old.Id);
        // Stopped under its own name it would stay stopped after a power cut
        Assert.All(this._engine.Stopped, name => Assert.Equal("lms-previous", name));
    }

    [Fact]
    public async Task OldContainerComesBackWhenTheNewOneDoesNotStart()
    {
        FakeContainer old = this._engine.Add("lms", "running");
        this._engine.Refuses = container => container.Id != old.Id;

        await Assert.ThrowsAsync<DockerApiException>(() => this._services.ReplaceAsync("lms", new CreateContainerParameters { Name = "lms" }, CancellationToken.None));

        this.OnlyRunning(container => container.Id == old.Id);
    }

    /// <summary>
    /// A power cut leaves the old container aside, alone or next to a new one that never started or that runs
    /// </summary>
    [Theory]
    [InlineData(null, true)]
    [InlineData("created", true)]
    [InlineData("running", false)]
    public async Task InterruptedReplacementIsEnded(string? successor, bool oldStays)
    {
        FakeContainer old = this._engine.Add("lms-previous", "exited");
        if (successor is not null)
            this._engine.Add("lms", successor);

        await this._services.RecoverAsync("lms", CancellationToken.None);

        this.OnlyRunning(container => container.Id == old.Id == oldStays);
    }

    #endregion

    #region Private methods

    /// <summary>
    /// Checks that one container is left, running with the name of the service
    /// </summary>
    /// <param name="expected">Whether it is the one expected</param>
    private void OnlyRunning(Func<FakeContainer, bool> expected)
    {
        FakeContainer left = Assert.Single(this._engine.Containers);
        Assert.Equal(("lms", "running"), (left.Name, left.Status));
        Assert.True(expected(left));
    }

    #endregion
}
