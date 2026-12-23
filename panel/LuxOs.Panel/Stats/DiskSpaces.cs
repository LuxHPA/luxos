using LuxOs.Panel.Configuration;
using LuxOs.Panel.Setup;
using LuxOs.Panel.Storage;
using Microsoft.Extensions.Options;

namespace LuxOs.Panel.Stats;

/// <summary>
/// The space of the disk of the data and of each place of the music on the disks of the appliance: the folder of the
/// system disk, every disk used as it is and every archive. A place not mounted has no reading; network shares have
/// none, since a share that does not answer would hold the reading up
/// </summary>
public sealed class DiskSpaces
{
    #region Fields

    /// <summary>
    /// The folder of the data of the appliance
    /// </summary>
    private readonly string _dataRoot;

    /// <summary>
    /// The settings of the appliance, with the places of the music
    /// </summary>
    private readonly ApplianceStore _store;

    #endregion

    #region Constructor

    /// <summary>
    /// Creates the reader
    /// </summary>
    /// <param name="options">The settings of the panel, with the folder of the data</param>
    /// <param name="store">The settings of the appliance, with the places of the music</param>
    public DiskSpaces(IOptions<PanelOptions> options, ApplianceStore store)
    {
        this._dataRoot = options.Value.DataRoot;
        this._store = store;
    }

    #endregion

    #region Public methods

    /// <summary>
    /// Reads the disks
    /// </summary>
    /// <returns>The space of the data, then of each place of the music that is mounted</returns>
    public IReadOnlyList<DiskReading> Read()
    {
        List<DiskReading> disks = [];
        if (Directory.Exists(this._dataRoot))
            disks.Add(Reading(DiskKind.Data, null, this._dataRoot));
        foreach (MusicLocation location in this._store.Current.Music ?? [])
        {
            if (location.Kind == MusicLocationKind.Share || !Directory.Exists(location.Where))
                continue;
            disks.Add(Reading(DiskKind.Music, location.Kind == MusicLocationKind.SystemFolder ? null : location.Label ?? location.Key, location.Where));
        }
        return disks;
    }

    #endregion

    #region Private methods

    /// <summary>
    /// The space of the disk a folder is on
    /// </summary>
    /// <param name="kind">What the disk holds</param>
    /// <param name="name">The name of the place of the music</param>
    /// <param name="folder">The folder</param>
    /// <returns>The reading</returns>
    private static DiskReading Reading(DiskKind kind, string? name, string folder)
    {
        DriveInfo drive = new DriveInfo(folder);
        return new DiskReading(kind, name, drive.TotalSize - drive.AvailableFreeSpace, drive.TotalSize);
    }

    #endregion
}
