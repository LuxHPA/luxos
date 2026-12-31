using System.Runtime.InteropServices;
using LuxOs.Panel.Catalog;
using LuxOs.Panel.Configuration;
using LuxOs.Panel.HostSystem;
using LuxOs.Panel.Player;
using LuxOs.Panel.Setup;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace LuxOs.Panel.Tests;

/// <summary>
/// The two machines of the appliance
/// </summary>
public static class Machines
{
    #region Public methods

    /// <summary>
    /// The catalog of the services on a machine
    /// </summary>
    /// <param name="options">The settings of the panel</param>
    /// <param name="platform">The machine</param>
    /// <returns>The catalog</returns>
    public static ServiceCatalog Catalog(PanelOptions options, HostPlatform platform) =>
        new ServiceCatalog(Options.Create(options), new ApplianceStore(Options.Create(options)), platform);

#if DEBUG
    /// <summary>
    /// The services of the panel on the sample PC or the sample Raspberry Pi
    /// </summary>
    /// <param name="data">The folder of the data</param>
    /// <param name="engine">The Docker Engine</param>
    /// <param name="raspberryPi">Whether the machine is a Raspberry Pi</param>
    /// <param name="replace">Puts other services in place of those of the sample</param>
    /// <returns>The host with the services, not started</returns>
    public static IHost Sample(string data, FakeDocker engine, bool raspberryPi, Action<IServiceCollection>? replace = null)
    {
        HostApplicationBuilder builder = Host.CreateApplicationBuilder();
        builder.Services.Configure<PanelOptions>(options =>
        {
            options.DataRoot = Directory.CreateDirectory(data).FullName;
            options.DockerEndpoint = engine.Endpoint;
            options.SampleRaspberryPi = raspberryPi;
        });
        PanelServices.Add(builder.Services, true);
        builder.Services.AddSingleton<IUnitManager, UnmanagedUnits>();
        replace?.Invoke(builder.Services);
        return builder.Build();
    }
#endif

    #endregion

    #region Properties

    /// <summary>
    /// A PC
    /// </summary>
    public static HostPlatform Pc { get; } = new HostPlatform("luxos", Architecture.X64, true, false);

    /// <summary>
    /// A Raspberry Pi
    /// </summary>
    public static HostPlatform RaspberryPi { get; } = new HostPlatform("luxos-rpi", Architecture.Arm64, false, true);

    #endregion
}
