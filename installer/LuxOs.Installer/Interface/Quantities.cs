using System.Globalization;

namespace LuxOs.Installer.Interface;

/// <summary>
/// The quantities as the page writes them, in the culture of the page
/// </summary>
public static class Quantities
{
    #region Static fields

    /// <summary>
    /// The decimal units of a size, the smallest first
    /// </summary>
    private static readonly string[] s_units = ["B", "kB", "MB", "GB", "TB", "PB"];

    #endregion

    #region Public methods

    /// <summary>
    /// The size of a disk in the largest decimal unit that keeps it at 1 or more, with one decimal at most, as the
    /// makers label their disks
    /// </summary>
    /// <param name="bytes">The size</param>
    /// <returns>The size, as <c>500.1 GB</c></returns>
    public static string DiskSize(long bytes)
    {
        double value = bytes;
        int unit = 0;
        while (value >= 1000 && unit < s_units.Length - 1)
        {
            value /= 1000;
            unit++;
        }
        return string.Create(CultureInfo.CurrentCulture, $"{value.ToString("0.#", CultureInfo.CurrentCulture)} {s_units[unit]}");
    }

    /// <summary>
    /// A share, without decimals
    /// </summary>
    /// <param name="percent">The share, 0 to 100</param>
    /// <returns>The share, as <c>42%</c></returns>
    public static string Percent(double percent) => Math.Floor(percent).ToString("0", CultureInfo.CurrentCulture) + "%";

    #endregion
}
