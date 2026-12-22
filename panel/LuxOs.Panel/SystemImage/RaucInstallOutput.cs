using System.Globalization;
using System.Text.RegularExpressions;

namespace LuxOs.Panel.SystemImage;

/// <summary>
/// The lines of <c>rauc install</c> on a pipe: the progress as <c> 40% Checking bundle done.</c>, the operation as
/// <c>installing</c> or <c>idle</c>, and the cause of a failure as <c>LastError: …</c>
/// </summary>
public static partial class RaucInstallOutput
{
    #region Constants

    /// <summary>
    /// The start of the line of a failure
    /// </summary>
    private const string ErrorPrefix = "LastError: ";

    #endregion

    #region Public methods

    /// <summary>
    /// The percentage of a progress line
    /// </summary>
    /// <param name="line">A line of the output</param>
    /// <param name="percent">The percentage, 0 to 100</param>
    /// <returns>Whether the line is a progress line</returns>
    public static bool TryProgress(string line, out int percent)
    {
        Match match = ProgressLine().Match(line);
        percent = match.Success ? int.Parse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture) : 0;
        return match.Success && percent <= 100;
    }

    /// <summary>
    /// The cause of a failure
    /// </summary>
    /// <param name="line">A line of the output</param>
    /// <returns>The cause, or <see langword="null"/> when the line reports none</returns>
    public static string? Error(string line) => line.StartsWith(ErrorPrefix, StringComparison.Ordinal) ? line[ErrorPrefix.Length..].Trim() : null;

    #endregion

    #region Private methods

    /// <summary>
    /// A progress line: the percentage on three columns, a space, the step
    /// </summary>
    [GeneratedRegex(@"^\s*(\d{1,3})% ")]
    private static partial Regex ProgressLine();

    #endregion
}
