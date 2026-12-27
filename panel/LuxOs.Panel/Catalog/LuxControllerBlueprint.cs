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
    #region Constants

    /// <summary>
    /// The variable with the address of LuxDSP
    /// </summary>
    private const string LuxDspVariable = "LUXCONTROLLER_LUXDSP";

    #endregion

    #region Public methods

    /// <summary>
    /// The address of LuxDSP a container of LuxController has
    /// </summary>
    /// <param name="variables">The variables of the container, as <c>NAME=value</c></param>
    /// <returns>The address, or <see langword="null"/> for a container that finds LuxDSP on the network</returns>
    public static string? LuxDspAddressOf(IEnumerable<string> variables) =>
        variables.FirstOrDefault(variable => variable.StartsWith($"{LuxDspVariable}=", StringComparison.Ordinal))?[(LuxDspVariable.Length + 1)..];

    #endregion

    #region Protected methods

    /// <inheritdoc />
    protected override void AddVariables(Dictionary<string, string> variables)
    {
        if (appliance.Current.LuxDspAddress is string address)
            variables[LuxDspVariable] = address;
    }

    #endregion
}
