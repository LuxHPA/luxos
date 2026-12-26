using System.Runtime.InteropServices;
using LuxOs.Panel.Configuration;
using LuxOs.Panel.HostSystem;
using LuxOs.Panel.Player;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace LuxOs.Panel.Tests;

/// <summary>
/// The two machines of the appliance
/// </summary>
public static class Machines
{
    #region Public methods

    /// <summary>
    /// The services of the panel on the sample PC or the sample Raspberry Pi
    /// </summary>
    /// <param name="data">The folder of the data</param>
    /// <param name="engine">The Docker Engine</param>
    /// <param name="raspberryPi">Whether the machine is a Raspberry Pi</param>
    /// <returns>The host with the services, not started</returns>
    public static IHost Sample(string data, FakeDocker engine, bool raspberryPi)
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
        return builder.Build();
    }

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
