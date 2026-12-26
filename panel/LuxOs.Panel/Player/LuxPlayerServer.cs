using LuxHPA.Api.Client;
using LuxHPA.Web.Hosting;
using LuxOs.Panel.Configuration;
using Microsoft.Extensions.Options;

namespace LuxOs.Panel.Player;

/// <summary>
/// The LuxDSP server LuxPlayer connects to: the one at an address, or the one it finds on the network. The setting is the
/// environment file of the unit of LuxPlayer, in the data of the appliance next to the folder of the player: there with an
/// address only, it survives the installations and goes in the backups
/// </summary>
/// <param name="units">The service manager of the host</param>
/// <param name="options">The settings of the panel</param>
public sealed class LuxPlayerServer(IUnitManager units, IOptions<PanelOptions> options)
{
    #region Constants

    /// <summary>
    /// What precedes the address in the file: the variable the unit hands to LuxPlayer, with the option of the server
    /// </summary>
    private const string Assignment = "LUXPLAYER_OPTIONS=-w ";

    #endregion

    #region Public methods

    /// <summary>
    /// Changes the server; a player that runs restarts to connect to it
    /// </summary>
    /// <param name="address">The address, or <see langword="null"/> for the server found on the network</param>
    /// <returns>A task that completes when the setting is kept and the restart asked</returns>
    public async Task SetAsync(LuxDspAddress? address)
    {
        if (address == this.Address)
            return;

        if (address is null)
            this.Clear();
        else
            DataFile.WriteText(this.SettingFile, $"{Assignment}{address}\n");
        if (await units.StateAsync(options.Value.LuxPlayerUnit) == UnitState.Active)
            await units.RestartAsync(options.Value.LuxPlayerUnit);
    }

    /// <summary>
    /// Goes back to the server found on the network, from the next start of the player
    /// </summary>
    public void Clear() => File.Delete(this.SettingFile);

    #endregion

    #region Properties

    /// <summary>
    /// The address of the server, or <see langword="null"/> for the one found on the network
    /// </summary>
    public LuxDspAddress? Address =>
        File.Exists(this.SettingFile) && File.ReadAllText(this.SettingFile).Trim() is string text && text.StartsWith(Assignment, StringComparison.Ordinal)
            ? LuxDspAddress.Parse(text[Assignment.Length..])
            : null;

    /// <summary>
    /// The environment file the unit reads
    /// </summary>
    private string SettingFile => Path.Combine(options.Value.DataRoot, "luxplayer.env");

    #endregion
}
