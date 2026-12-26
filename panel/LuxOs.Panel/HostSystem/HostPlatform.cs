using System.Runtime.InteropServices;
using LuxOs.Panel.Sound;
using LuxOs.Panel.SystemImage;

namespace LuxOs.Panel.HostSystem;

/// <summary>
/// What the machine of the appliance is, from which the panel tells a PC from a Raspberry Pi: facts of the system image
/// and of its processor, the same for as long as the panel runs
/// </summary>
/// <param name="ImageId">The name of the system image, which its bundles carry before their version, as <c>luxos</c></param>
/// <param name="Architecture">The architecture of the processor</param>
/// <param name="Zfs">Whether the system has ZFS, on which the archives are</param>
/// <param name="BoardSoundCard">Whether the system sets the sound card of its board</param>
public sealed record HostPlatform(string ImageId, Architecture Architecture, bool Zfs, bool BoardSoundCard)
{
    #region Constants

    /// <summary>
    /// The files of the host as its first process sees them, the same from the container of the panel, which shares the
    /// processes of the host, and from a panel that is a service of the host
    /// </summary>
    public const string HostRoot = "/proc/1/root";

    /// <summary>
    /// The command of the ZFS archives on the host
    /// </summary>
    private const string ZpoolCommand = "/usr/sbin/zpool";

    /// <summary>
    /// The field of the name of the image
    /// </summary>
    private const string ImageIdField = "IMAGE_ID";

    #endregion

    #region Public methods

    /// <summary>
    /// Reads the facts of a host
    /// </summary>
    /// <param name="root">The folder of its files</param>
    /// <param name="architecture">The architecture of its processor</param>
    /// <returns>The facts</returns>
    /// <exception cref="InvalidDataException">The system is not an image of Lux OS</exception>
    public static HostPlatform Read(string root, Architecture architecture) => new HostPlatform(
        OsRelease.Field(File.ReadAllText(Path.Join(root, OsRelease.HostFile)), ImageIdField) ?? throw new InvalidDataException($"{OsRelease.HostFile} has no {ImageIdField}"),
        architecture,
        File.Exists(Path.Join(root, ZpoolCommand)),
        File.Exists(Path.Join(root, HostSoundCard.Command)));

    #endregion

    #region Properties

    /// <summary>
    /// The archive of LuxPlayer for this machine in its releases, as <c>luxplayer-linux-x64.tar.gz</c>
    /// </summary>
    public string LuxPlayerArchive => $"luxplayer-linux-{this.Architecture.ToString().ToLowerInvariant()}.tar.gz";

    #endregion
}
