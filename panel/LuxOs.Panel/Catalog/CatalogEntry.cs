using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using LuxHPA.Api;
using LuxOs.Panel.Releases;

namespace LuxOs.Panel.Catalog;

/// <summary>
/// A service of the catalog, with all the panel knows of it
/// </summary>
/// <param name="Id">The service</param>
/// <param name="Name">Its product name</param>
/// <param name="Update">How it moves to a new version</param>
/// <param name="Container">Its container, or <see langword="null"/> for a native service</param>
public sealed record CatalogEntry(ServiceId Id, string Name, UpdatePolicy Update, ContainerBlueprint? Container)
{
    #region Properties

    /// <summary>
    /// What the first setup says of a service it can install, by its key among the texts of the services; none for one
    /// the appliance always has, which cannot be uninstalled
    /// </summary>
    public string? Description { get; init; }

    /// <summary>
    /// Whether it can be uninstalled
    /// </summary>
    public bool Removable => this.Description is not null;

    /// <summary>
    /// The only architecture its image is published for, none for a service every appliance can run
    /// </summary>
    public Architecture? Architecture { get; init; }

    /// <summary>
    /// The port of its web interface on the host, if it has one
    /// </summary>
    public int? WebPort { get; init; }

    /// <summary>
    /// The path of its web interface on the port
    /// </summary>
    public string WebPath { get; init; } = string.Empty;

    /// <summary>
    /// How a service without a web interface is reached, by the key of its text, if there is something to say
    /// </summary>
    public string? AccessText { get; init; }

    /// <summary>
    /// The source LuxDSP plays when this is the media server of the appliance; none for a media server with accounts
    /// and for the other services
    /// </summary>
    public SourceUpdate? Source { get; init; }

    /// <summary>
    /// What LuxDSP proposes when this is the media server of the appliance and has accounts, which the person creates
    /// </summary>
    public ProposedSource? ProposedSource { get; init; }

    /// <summary>
    /// Whether it is a media server, of which one at a time is installed
    /// </summary>
    public bool MediaServer => this.Source is not null || this.ProposedSource is not null;

    /// <summary>
    /// The release tags of its image
    /// </summary>
    public Regex ReleaseTags => this.Container?.ReleaseTags ?? SemanticVersion.Numbers();

    /// <summary>
    /// The repository of the releases of a service of Lux
    /// </summary>
    public string? ReleaseRepository { get; init; }

    /// <summary>
    /// The name the screen of the console knows it by, none for a service the screen leaves out
    /// </summary>
    public string? ConsoleName { get; init; }

    /// <summary>
    /// Whether its container writes its data while it runs, so that a backup stops it
    /// </summary>
    public bool WritesData { get; init; }

    /// <summary>
    /// The paths a backup leaves out, under the data of the appliance, with their contents
    /// </summary>
    public IReadOnlyList<string> BackupExcluded { get; init; } = [];

    /// <summary>
    /// The paths that go in a backup with their contents, inside a path left out
    /// </summary>
    public IReadOnlyList<string> BackupKept { get; init; } = [];

    #endregion
}
