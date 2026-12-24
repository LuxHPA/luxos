using LuxOs.Panel.Storage;

namespace LuxOs.Panel.Stats;

/// <summary>
/// The space of each place of the music, network shares included. A share that does not answer holds its reading up,
/// so a reading waits a little and then leaves the share without a value; the reading of a share still running is not
/// started again
/// </summary>
public sealed class MusicSpaces
{
    #region Static fields

    /// <summary>
    /// How long a reading waits for a share
    /// </summary>
    private static readonly TimeSpan s_wait = TimeSpan.FromSeconds(2);

    #endregion

    #region Fields

    /// <summary>
    /// The last reading of each place, by its folder
    /// </summary>
    private readonly Dictionary<string, Task<Space?>> _readings = [];

    /// <summary>
    /// Guards the readings
    /// </summary>
    private readonly Lock _lock = new Lock();

    #endregion

    #region Public methods

    /// <summary>
    /// Reads the space of the places of the music
    /// </summary>
    /// <param name="locations">The places</param>
    /// <returns>The space of each place that answered, by its folder</returns>
    public async Task<IReadOnlyDictionary<string, Space>> ReadAsync(IEnumerable<MusicLocation> locations)
    {
        List<(string Where, Task<Space?> Reading)> readings = [];
        lock (this._lock)
        {
            foreach (MusicLocation location in locations)
            {
                if (!this._readings.TryGetValue(location.Where, out Task<Space?>? reading) || reading.IsCompleted)
                    this._readings[location.Where] = reading = Task.Run(() => Read(location.Where));
                readings.Add((location.Where, reading));
            }
        }

        Dictionary<string, Space> spaces = [];
        foreach ((string where, Task<Space?> reading) in readings)
        {
            try
            {
                if (await reading.WaitAsync(s_wait) is Space space)
                    spaces[where] = space;
            }
            catch (TimeoutException)
            {
                // The share does not answer: it has no value this time
            }
        }
        return spaces;
    }

    #endregion

    #region Private methods

    /// <summary>
    /// The space of the disk or the share mounted on a folder. Without its mount the folder is one of the system disk,
    /// whose space is not that of the place
    /// </summary>
    /// <param name="folder">The folder</param>
    /// <returns>The space, none when nothing is mounted there</returns>
    private static Space? Read(string folder)
    {
        try
        {
            return DriveInfo.GetDrives().FirstOrDefault(drive => drive.Name == folder) is DriveInfo mounted
                ? new Space(mounted.TotalSize - mounted.AvailableFreeSpace, mounted.TotalSize)
                : null;
        }
        catch (IOException)
        {
            return null;
        }
    }

    #endregion
}

/// <summary>
/// The space of a place of the music
/// </summary>
/// <param name="UsedBytes">The bytes used</param>
/// <param name="TotalBytes">The bytes in all</param>
public sealed record Space(long UsedBytes, long TotalBytes);
