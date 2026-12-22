namespace LuxOs.Panel.Catalog;

/// <summary>
/// How a service moves to a new version
/// </summary>
public enum UpdatePolicy
{
    /// <summary>
    /// With the other Lux services, to the same version of Lux
    /// </summary>
    Lux,

    /// <summary>
    /// By the release tags of its image
    /// </summary>
    Image,

    /// <summary>
    /// By itself, inside its container
    /// </summary>
    Self,
}
