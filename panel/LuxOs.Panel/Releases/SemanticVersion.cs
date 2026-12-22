using System.Globalization;

namespace LuxOs.Panel.Releases;

/// <summary>
/// A release version, <c>major.minor.patch</c>; a tag with anything else, as <c>9.2.0-dev</c> or <c>latest</c>, is no release
/// </summary>
/// <param name="Major">The major number</param>
/// <param name="Minor">The minor number</param>
/// <param name="Patch">The patch number</param>
public readonly record struct SemanticVersion(int Major, int Minor, int Patch) : IComparable<SemanticVersion>
{
    #region Public methods

    /// <summary>
    /// Reads a release version
    /// </summary>
    /// <param name="text">The text, as <c>0.4.0</c></param>
    /// <param name="version">The version read</param>
    /// <returns>Whether <paramref name="text"/> is a release version</returns>
    public static bool TryParse(string? text, out SemanticVersion version)
    {
        version = default;
        string[] parts = (text ?? string.Empty).Split('.');
        if (parts.Length != 3)
            return false;

        int[] numbers = new int[3];
        for (int index = 0; index < 3; index++)
        {
            if (parts[index].Length == 0 || !parts[index].All(char.IsAsciiDigit)
                || !int.TryParse(parts[index], NumberStyles.None, CultureInfo.InvariantCulture, out numbers[index]))
                return false;
        }
        version = new SemanticVersion(numbers[0], numbers[1], numbers[2]);
        return true;
    }

    /// <summary>
    /// The highest release version among <paramref name="tags"/>
    /// </summary>
    /// <param name="tags">Tags, release versions or not</param>
    /// <returns>The highest release version, or <see langword="null"/> when none is one</returns>
    public static SemanticVersion? Highest(IEnumerable<string> tags)
    {
        SemanticVersion? highest = null;
        foreach (string tag in tags)
        {
            if (TryParse(tag, out SemanticVersion version) && (highest is null || version.CompareTo(highest.Value) > 0))
                highest = version;
        }
        return highest;
    }

    /// <inheritdoc />
    public int CompareTo(SemanticVersion other)
    {
        int major = this.Major.CompareTo(other.Major);
        if (major != 0)
            return major;

        int minor = this.Minor.CompareTo(other.Minor);
        return minor != 0 ? minor : this.Patch.CompareTo(other.Patch);
    }

    /// <inheritdoc />
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{this.Major}.{this.Minor}.{this.Patch}");

    #endregion

    #region Operators

    /// <summary>
    /// Whether <paramref name="left"/> comes after <paramref name="right"/>
    /// </summary>
    public static bool operator >(SemanticVersion left, SemanticVersion right) => left.CompareTo(right) > 0;

    /// <summary>
    /// Whether <paramref name="left"/> comes before <paramref name="right"/>
    /// </summary>
    public static bool operator <(SemanticVersion left, SemanticVersion right) => left.CompareTo(right) < 0;

    /// <summary>
    /// Whether <paramref name="left"/> is <paramref name="right"/> or comes after it
    /// </summary>
    public static bool operator >=(SemanticVersion left, SemanticVersion right) => left.CompareTo(right) >= 0;

    /// <summary>
    /// Whether <paramref name="left"/> is <paramref name="right"/> or comes before it
    /// </summary>
    public static bool operator <=(SemanticVersion left, SemanticVersion right) => left.CompareTo(right) <= 0;

    #endregion
}
