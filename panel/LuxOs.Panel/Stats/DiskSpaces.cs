using LuxOs.Panel.Configuration;
using Microsoft.Extensions.Options;

namespace LuxOs.Panel.Stats;

/// <summary>
/// The space of the disks of the data and of the music, read on their folders; a folder not there, as music not mounted,
/// has no reading
/// </summary>
public sealed class DiskSpaces
{
    #region Fields

    /// <summary>
    /// The folders, by what they hold
    /// </summary>
    private readonly IReadOnlyList<(DiskKind Kind, string Folder)> _folders;

    #endregion

    #region Constructor

    /// <summary>
    /// Creates the reader
    /// </summary>
    /// <param name="options">The settings of the panel, with the folders</param>
    public DiskSpaces(IOptions<PanelOptions> options)
    {
        this._folders = [(DiskKind.Data, options.Value.DataRoot), (DiskKind.Music, options.Value.MusicPath)];
    }

    #endregion

    #region Public methods

    /// <summary>
    /// Reads the disks
    /// </summary>
    /// <returns>The space of each disk whose folder is there</returns>
    public IReadOnlyList<DiskReading> Read()
    {
        List<DiskReading> disks = [];
        foreach ((DiskKind kind, string folder) in this._folders)
        {
            if (!Directory.Exists(folder))
                continue;

            DriveInfo drive = new DriveInfo(folder);
            disks.Add(new DiskReading(kind, drive.TotalSize - drive.AvailableFreeSpace, drive.TotalSize));
        }
        return disks;
    }

    #endregion
}
