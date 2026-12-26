using LuxOs.Commands;
using LuxOs.Installer.Commands;

namespace LuxOs.Installer.Disks;

/// <summary>
/// The block devices of the machine, from <c>lsblk</c>
/// </summary>
public sealed class LsblkBlockDevices : IBlockDeviceSource
{
    #region Fields

    /// <summary>
    /// The runner of the commands
    /// </summary>
    private readonly ICommandRunner _commands;

    #endregion

    #region Constructor

    /// <summary>
    /// Creates the source
    /// </summary>
    /// <param name="commands">The runner of the commands</param>
    public LsblkBlockDevices(ICommandRunner commands)
    {
        this._commands = commands;
    }

    #endregion

    #region Public methods

    /// <inheritdoc />
    public Task<string> ReadAsync(CancellationToken cancellationToken) =>
        this._commands.RunAsync("lsblk", BlockDevice.Arguments(BlockDeviceReport.Columns), cancellationToken);

    #endregion
}
