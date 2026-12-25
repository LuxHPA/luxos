using LuxOs.Panel.Catalog;
using LuxOs.Panel.Releases;

namespace LuxOs.Panel.Operations;

/// <summary>
/// The update each service can take, from the last check of the versions
/// </summary>
public static class ServiceUpdates
{
    #region Public methods

    /// <summary>
    /// The version a service can move to, with the reason it is not known when its source did not answer: for LuxDSP
    /// and LuxPlayer their latest release, for a service in an image its latest release tag, for one that comes with
    /// Lux OS the latest release of Lux OS
    /// </summary>
    /// <param name="result">The last check, none before the first one ends</param>
    /// <param name="entry">The service</param>
    /// <returns>The version and the reason</returns>
    public static (SemanticVersion? Version, string? Error) Available(UpdateResult? result, CatalogEntry entry) => (result, entry.Update) switch
    {
        (null, _) => (null, null),
        (_, UpdatePolicy.Lux) => (result.Lux.Value?.VersionOf(entry.Id), result.Lux.Error),
        (_, UpdatePolicy.Image) when result.Images.GetValueOrDefault(entry.Id) is Available<SemanticVersion?> image => (image.Value, image.Error),
        (_, UpdatePolicy.System) => (result.System.Value?.Version, result.System.Error),
        _ => (null, null),
    };

    /// <summary>
    /// The version a service can be updated to: the one available when it runs an older one; the panel updates itself
    /// only from its container
    /// </summary>
    /// <param name="result">The last check</param>
    /// <param name="status">The service</param>
    /// <returns>The version, none when the service is up to date or its update is not known</returns>
    public static SemanticVersion? Update(UpdateResult? result, ServiceStatus status) =>
        Available(result, status.Entry).Version is SemanticVersion latest
        && (status.Entry.Id != ServiceId.Panel || status.ContainerId is not null)
        && SemanticVersion.TryParse(status.Version, out SemanticVersion installed) && installed < latest
            ? latest
            : null;

    #endregion
}
