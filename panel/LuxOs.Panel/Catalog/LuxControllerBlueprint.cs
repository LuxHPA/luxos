using LuxOs.Panel.Configuration;
using LuxOs.Panel.Setup;

namespace LuxOs.Panel.Catalog;

/// <summary>
/// LuxController, with the address of the LuxDSP of the appliance; without one it finds LuxDSP on the network
/// </summary>
/// <param name="options">The settings of the panel</param>
/// <param name="appliance">The configuration of the appliance</param>
public sealed class LuxControllerBlueprint(PanelOptions options, ApplianceStore appliance) : LuxBlueprint(options, "luxcontroller", options.LuxControllerPort)
{
    #region Protected methods

    /// <inheritdoc />
    protected override void AddVariables(Dictionary<string, string> variables)
    {
        if (appliance.Current.LuxDspAddress is string address)
            variables["LUXCONTROLLER_LUXDSP"] = address;
    }

    #endregion
}
