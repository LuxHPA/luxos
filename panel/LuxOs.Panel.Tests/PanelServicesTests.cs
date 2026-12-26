using System.Runtime.InteropServices;
using LuxOs.Panel.Configuration;
using LuxOs.Panel.Containers;
using LuxOs.Panel.HostSystem;
using LuxOs.Panel.Operations;
using LuxOs.Panel.Setup;
using LuxOs.Panel.Stats;
using LuxOs.Panel.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace LuxOs.Panel.Tests;

/// <summary>
/// The services of the panel on each appliance
/// </summary>
public sealed class PanelServicesTests : IDisposable
{
    #region Fields

    /// <summary>
    /// The data root
    /// </summary>
    private readonly string _folder = Directory.CreateTempSubdirectory("panel").FullName;

    #endregion

    #region Public methods

    /// <summary>
    /// Every service finds what it needs, on both appliances
    /// </summary>
    /// <param name="playerOnly">Whether the appliance runs LuxPlayer alone</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ServicesAreComplete(bool playerOnly)
    {
        using IHost host = this.Build(playerOnly);

        Assert.NotEmpty(host.Services.GetServices<IHostedService>());
        Assert.NotNull(host.Services.GetRequiredService<SetupWizard>());
        Assert.NotNull(host.Services.GetRequiredService<UpdateCheck>());
    }

    /// <summary>
    /// An appliance that runs LuxPlayer alone has nothing of Docker and of the storage, and reads its services without them
    /// </summary>
    /// <returns>A task that completes with the test</returns>
    [Fact]
    public async Task PlayerOnlyGoesWithoutDocker()
    {
        using IHost host = this.Build(true);
        ServiceBoard board = host.Services.GetRequiredService<ServiceBoard>();

        await board.RefreshAsync(CancellationToken.None);

        Assert.Null(host.Services.GetService<DockerHost>());
        Assert.Null(host.Services.GetService<IDiskInventory>());
        Assert.Null(host.Services.GetService<IArchiveHost>());
        Assert.Null(host.Services.GetService<MusicSpaces>());
        Assert.Null(board.DockerProblem);
        Assert.Equal(["LuxPlayer", "Admin"], board.Statuses.Select(status => status.Entry.Name));
    }

    /// <summary>
    /// The pages an appliance does without go with those under them
    /// </summary>
    /// <param name="playerOnly">Whether the appliance runs LuxPlayer alone</param>
    /// <param name="address">The address</param>
    /// <param name="expected">Whether the appliance has the page</param>
    [Theory]
    [InlineData(true, "music/archive/vault", false)]
    [InlineData(true, "Backup", false)]
    [InlineData(true, "settings/remote", false)]
    [InlineData(true, "settings/sound-card", true)]
    [InlineData(true, "", true)]
    [InlineData(false, "music/archive/vault", true)]
    [InlineData(false, "settings/remote", true)]
    [InlineData(false, "settings/sound-card", false)]
    public void PagesFollowTheAppliance(bool playerOnly, string address, bool expected)
    {
        using IHost host = this.Build(playerOnly);

        Assert.Equal(expected, host.Services.GetRequiredService<AppliancePages>().Has(address));
    }

    /// <inheritdoc />
    public void Dispose() => Directory.Delete(this._folder, true);

    #endregion

    #region Private methods

    /// <summary>
    /// Builds the services of an appliance, with those a service lacks as an error
    /// </summary>
    /// <param name="playerOnly">Whether the appliance runs LuxPlayer alone</param>
    /// <returns>The host of the services</returns>
    private IHost Build(bool playerOnly)
    {
        HostApplicationBuilder builder = Host.CreateApplicationBuilder();
        builder.ConfigureContainer(new DefaultServiceProviderFactory(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true }));
        builder.Services.Configure<PanelOptions>(options =>
        {
            options.DataRoot = this._folder;
            options.PlayerOnly = playerOnly;
        });
        PanelServices.Add(builder.Services, playerOnly, false);
        // The machine that runs the tests is not an appliance
        builder.Services.AddSingleton(new HostPlatform("luxos", Architecture.X64, true, false));
        return builder.Build();
    }

    #endregion
}
