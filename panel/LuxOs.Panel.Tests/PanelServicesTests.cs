using LuxOs.Panel.Configuration;
using LuxOs.Panel.HostSystem;
using LuxOs.Panel.Operations;
using LuxOs.Panel.Setup;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace LuxOs.Panel.Tests;

/// <summary>
/// The services of the panel and its pages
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
    /// Every service finds what it needs, one that does not is an error as the host is built
    /// </summary>
    [Fact]
    public void ServicesAreComplete()
    {
        HostApplicationBuilder builder = Host.CreateApplicationBuilder();
        builder.ConfigureContainer(new DefaultServiceProviderFactory(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true }));
        builder.Services.Configure<PanelOptions>(options => options.DataRoot = this._folder);
        PanelServices.Add(builder.Services, false);
        // The machine that runs the tests is not an appliance
        builder.Services.AddSingleton(Machines.Pc);
        using IHost host = builder.Build();

        Assert.NotEmpty(host.Services.GetServices<IHostedService>());
        Assert.NotNull(host.Services.GetRequiredService<SetupWizard>());
        Assert.NotNull(host.Services.GetRequiredService<UpdateCheck>());
    }

    /// <summary>
    /// The page of the sound card is on the board that sets one, the others everywhere
    /// </summary>
    /// <param name="address">The address</param>
    /// <param name="onPc">Whether a PC has the page</param>
    [Theory]
    [InlineData("settings/sound-card", false)]
    [InlineData("Settings/Sound-Card/", false)]
    [InlineData("settings/remote", true)]
    [InlineData("music/archive/vault", true)]
    [InlineData("", true)]
    public void PagesFollowTheMachine(string address, bool onPc)
    {
        Assert.Equal(onPc, new AppliancePages(Machines.Pc).Has(address));
        Assert.True(new AppliancePages(Machines.RaspberryPi).Has(address));
    }

    /// <inheritdoc />
    public void Dispose() => Directory.Delete(this._folder, true);

    #endregion
}
