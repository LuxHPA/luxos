using System.Globalization;

namespace LuxOs.Panel.Interface;

/// <summary>
/// The quantities of the statistics as the pages write them, in the culture of the page
/// </summary>
public static class Quantities
{
    #region Static fields

    /// <summary>
    /// The decimal units of a size, the smallest first
    /// </summary>
    private static readonly string[] s_units = ["B", "kB", "MB", "GB", "TB", "PB"];

    /// <summary>
    /// The binary units of a size, the smallest first
    /// </summary>
    private static readonly string[] s_binaryUnits = ["B", "KiB", "MiB", "GiB", "TiB", "PiB"];

    #endregion

    #region Public methods

    /// <summary>
    /// A size in the largest decimal unit that keeps it at 1 or more, as the makers label their disks, with one decimal
    /// from the megabyte up
    /// </summary>
    /// <param name="bytes">The size</param>
    /// <returns>The size, as <c>3.4 GB</c></returns>
    public static string Bytes(long bytes) => Scaled(bytes, 1000, s_units);

    /// <summary>
    /// An amount of memory in the largest binary unit that keeps it at 1 or more, as memory is made, with one decimal
    /// from the mebibyte up
    /// </summary>
    /// <param name="bytes">The amount</param>
    /// <returns>The amount, as <c>3.4 GiB</c></returns>
    public static string Memory(long bytes) => Scaled(bytes, 1024, s_binaryUnits);

    /// <summary>
    /// A share, with one decimal
    /// </summary>
    /// <param name="percent">The share, 0 to 100</param>
    /// <returns>The share, as <c>12.5%</c></returns>
    public static string Percent(double percent) => (percent / 100).ToString("0.0%", CultureInfo.CurrentCulture);

    /// <summary>
    /// A temperature in degrees Celsius, without decimals
    /// </summary>
    /// <param name="celsius">The temperature</param>
    /// <returns>The temperature, as <c>48 °C</c></returns>
    public static string Celsius(double celsius) => string.Create(CultureInfo.CurrentCulture, $"{celsius:0} °C");

    /// <summary>
    /// A moment in the time of the appliance, with date and time
    /// </summary>
    /// <param name="time">The moment</param>
    /// <returns>The text</returns>
    public static string Time(DateTimeOffset time) => time.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);

    /// <summary>
    /// A length of time in hours and minutes
    /// </summary>
    /// <param name="span">The length</param>
    /// <returns>The text</returns>
    public static string Duration(TimeSpan span) => span.TotalHours >= 1
        ? string.Create(CultureInfo.CurrentCulture, $"{(int)span.TotalHours} h {span.Minutes:00} min")
        : string.Create(CultureInfo.CurrentCulture, $"{Math.Max(span.Minutes, 1)} min");

    #endregion

    #region Private methods

    /// <summary>
    /// A size in the largest unit that keeps it at 1 or more, with one decimal from the third unit up
    /// </summary>
    /// <param name="bytes">The size</param>
    /// <param name="step">How many of a unit make the next one</param>
    /// <param name="units">The units, the smallest first</param>
    /// <returns>The size with its unit</returns>
    private static string Scaled(long bytes, int step, string[] units)
    {
        double value = bytes;
        int unit = 0;
        while (value >= step && unit < units.Length - 1)
        {
            value /= step;
            unit++;
        }
        return $"{value.ToString(unit >= 2 ? "0.0" : "0", CultureInfo.CurrentCulture)} {units[unit]}";
    }

    #endregion
}
