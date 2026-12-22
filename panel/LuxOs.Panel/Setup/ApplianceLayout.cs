using LuxOs.Panel.Catalog;

namespace LuxOs.Panel.Setup;

/// <summary>
/// What an appliance runs: a media server, LuxDSP and LuxPlayer, each or not
/// </summary>
public sealed class ApplianceLayout
{
    #region Static fields

    /// <summary>
    /// The media server, LuxDSP and LuxPlayer
    /// </summary>
    public static readonly ApplianceLayout AllInOne = new ApplianceLayout("allInOne", true, true, true);

    /// <summary>
    /// The media server and LuxDSP
    /// </summary>
    public static readonly ApplianceLayout ServerOnly = new ApplianceLayout("serverOnly", true, true, false);

    /// <summary>
    /// LuxDSP alone
    /// </summary>
    public static readonly ApplianceLayout DspOnly = new ApplianceLayout("dspOnly", false, true, false);

    /// <summary>
    /// LuxDSP and LuxPlayer
    /// </summary>
    public static readonly ApplianceLayout LuxOnly = new ApplianceLayout("luxOnly", false, true, true);

    /// <summary>
    /// LuxPlayer alone
    /// </summary>
    public static readonly ApplianceLayout PlayerOnly = new ApplianceLayout("playerOnly", false, false, true);

    #endregion

    #region Constructor

    /// <summary>
    /// Creates a layout
    /// </summary>
    /// <param name="key">Its key among the texts and in the settings</param>
    /// <param name="mediaServer">Whether it runs a media server</param>
    /// <param name="luxDsp">Whether it runs LuxDSP</param>
    /// <param name="player">Whether it runs LuxPlayer</param>
    private ApplianceLayout(string key, bool mediaServer, bool luxDsp, bool player)
    {
        this.Key = key;
        this.MediaServer = mediaServer;
        this.LuxDsp = luxDsp;
        this.Player = player;
    }

    #endregion

    #region Public methods

    /// <summary>
    /// The services the layout installs, in the order they are installed: LuxDSP first, so that the media server finds
    /// it, then LuxPlayer, then the media server, then Caddy, which every layout runs
    /// </summary>
    /// <param name="mediaServer">The media server chosen, for a layout with one</param>
    /// <returns>The services</returns>
    public IReadOnlyList<ServiceId> Services(ServiceId? mediaServer) =>
    [
        .. this.LuxDsp ? [ServiceId.LuxDsp] : Array.Empty<ServiceId>(),
        .. this.Player ? [ServiceId.LuxPlayer] : Array.Empty<ServiceId>(),
        .. this.MediaServer && mediaServer is ServiceId server ? [server] : Array.Empty<ServiceId>(),
        ServiceId.Caddy,
    ];

    /// <summary>
    /// A layout by its key
    /// </summary>
    /// <param name="key">The key</param>
    /// <returns>The layout</returns>
    public static ApplianceLayout Of(string key) => All.Single(layout => layout.Key == key);

    #endregion

    #region Properties

    /// <summary>
    /// The layouts, from the fullest
    /// </summary>
    public static IReadOnlyList<ApplianceLayout> All { get; } = [AllInOne, ServerOnly, DspOnly, LuxOnly, PlayerOnly];

    /// <summary>
    /// The key of the layout among the texts and in the settings
    /// </summary>
    public string Key { get; }

    /// <summary>
    /// Whether the layout runs a media server
    /// </summary>
    public bool MediaServer { get; }

    /// <summary>
    /// Whether the layout runs LuxDSP
    /// </summary>
    public bool LuxDsp { get; }

    /// <summary>
    /// Whether the layout runs LuxPlayer
    /// </summary>
    public bool Player { get; }

    #endregion
}
