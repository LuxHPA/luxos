using LuxOs.Panel.Configuration;

namespace LuxOs.Panel.Catalog;

/// <summary>
/// A server of Lux: its image among those of Lux High Precision Audio, listening on all the addresses of the host, with
/// its data in one folder. Its container, the folder of its data and its variables carry its name
/// </summary>
/// <param name="options">The settings of the panel</param>
/// <param name="name">The name of the server, as <c>luxdsp</c></param>
/// <param name="port">Its port on the host</param>
public abstract class LuxBlueprint(PanelOptions options, string name, int port) : ContainerBlueprint(options, name)
{
    #region Protected methods

    /// <inheritdoc />
    protected override IReadOnlyDictionary<string, string> Environment()
    {
        string prefix = this.ContainerName.ToUpperInvariant();
        Dictionary<string, string> variables = new Dictionary<string, string>
        {
            [$"{prefix}_BIND"] = $"0.0.0.0:{port}",
            [$"{prefix}_DATA_DIR"] = "/data",
        };
        this.AddVariables(variables);
        return variables;
    }

    /// <summary>
    /// Adds the variables only this server has
    /// </summary>
    /// <param name="variables">The variables of the container, by name</param>
    protected abstract void AddVariables(Dictionary<string, string> variables);

    /// <inheritdoc />
    protected override IEnumerable<string> Binds() => [$"{this.DataFolder}:/data"];

    #endregion

    #region Properties

    /// <inheritdoc />
    public override string Repository => $"ghcr.io/luxhpa/{this.ContainerName}";

    /// <inheritdoc />
    public override string ContainerName { get; } = name;

    #endregion
}
