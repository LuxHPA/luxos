namespace LuxOs.Panel.Catalog;

/// <summary>
/// How a service moves to a new version
/// </summary>
public enum UpdatePolicy
{
    /// <summary>
    /// With the other Lux services, each to its latest release
    /// </summary>
    Lux,

    /// <summary>
    /// By the release tags of its image
    /// </summary>
    Image,

    /// <summary>
    /// With Lux OS, which carries it in its image
    /// </summary>
    System,
}
