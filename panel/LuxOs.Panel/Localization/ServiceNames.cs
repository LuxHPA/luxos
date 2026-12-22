using LuxOs.Panel.Catalog;
using Microsoft.Extensions.Localization;

namespace LuxOs.Panel.Localization;

/// <summary>
/// The names of the services in the interface: a product name as the catalog gives it, a name with a text of its own,
/// as the panel, in the language of the page
/// </summary>
public static class ServiceNames
{
    #region Public methods

    /// <summary>
    /// The name of a service in the language of the page
    /// </summary>
    /// <param name="texts">The texts of the interface</param>
    /// <param name="entry">The service</param>
    /// <returns>The text <c>services.names.&lt;service&gt;</c> when it exists, otherwise the name of the catalog</returns>
    public static string ServiceName(this IStringLocalizer<Strings> texts, CatalogEntry entry)
    {
        string id = entry.Id.ToString();
        LocalizedString name = texts[$"services.names.{char.ToLowerInvariant(id[0])}{id[1..]}"];
        return name.ResourceNotFound ? entry.Name : name.Value;
    }

    #endregion
}
