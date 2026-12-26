using System.Runtime.InteropServices;
using LuxOs.Panel.HostSystem;

namespace LuxOs.Panel.Tests;

/// <summary>
/// The two machines of the appliance
/// </summary>
public static class Machines
{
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
