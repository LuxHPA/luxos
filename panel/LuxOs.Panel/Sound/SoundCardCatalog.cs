using System.Text.Json;

namespace LuxOs.Panel.Sound;

/// <summary>
/// The sound cards Lux OS knows, from <c>cards.json</c> in the assembly
/// </summary>
public static class SoundCardCatalog
{
    #region Constants

    /// <summary>
    /// The resource of the catalog
    /// </summary>
    private const string Resource = "LuxOs.Panel.Sound.cards.json";

    #endregion

    #region Private methods

    /// <summary>
    /// Reads the catalog
    /// </summary>
    /// <returns>The cards</returns>
    private static IReadOnlyList<SoundCard> Load()
    {
        using Stream resource = typeof(SoundCardCatalog).Assembly.GetManifestResourceStream(Resource)!;
        return JsonSerializer.Deserialize<IReadOnlyList<SoundCard>>(resource, JsonSerializerOptions.Web)!;
    }

    #endregion

    #region Properties

    /// <summary>
    /// The cards
    /// </summary>
    public static IReadOnlyList<SoundCard> Cards { get; } = Load();

    #endregion
}
