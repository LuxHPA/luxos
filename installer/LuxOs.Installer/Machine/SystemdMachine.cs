using LuxOs.Installer.Commands;

namespace LuxOs.Installer.Machine;

/// <summary>
/// The machine, restarted through systemd
/// </summary>
public sealed class SystemdMachine : IMachine
{
    #region Fields

    /// <summary>
    /// The runner of the commands
    /// </summary>
    private readonly ICommandRunner _commands;

    #endregion

    #region Constructor

    /// <summary>
    /// Creates the machine
    /// </summary>
    /// <param name="commands">The runner of the commands</param>
    public SystemdMachine(ICommandRunner commands)
    {
        this._commands = commands;
    }

    #endregion

    #region Public methods

    /// <inheritdoc />
    public Task RestartAsync(CancellationToken cancellationToken) => this._commands.RunAsync("systemctl", ["reboot"], cancellationToken);

    #endregion
}
