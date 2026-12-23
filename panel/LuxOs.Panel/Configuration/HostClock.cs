namespace LuxOs.Panel.Configuration;

/// <summary>
/// The local time of the panel: the container runs in UTC, while every time the pages show, as of alerts, checks and
/// backups, is read in the time zone of the appliance
/// </summary>
public static class HostClock
{
    #region Public methods

    /// <summary>
    /// Makes a time zone the local one of the process
    /// </summary>
    /// <param name="zone">The time zone, by its IANA name</param>
    public static void Follow(string zone)
    {
        if (!TimeZoneInfo.TryFindSystemTimeZoneById(zone, out _))
            return;
        Environment.SetEnvironmentVariable("TZ", zone);
        TimeZoneInfo.ClearCachedData();
    }

    #endregion
}
