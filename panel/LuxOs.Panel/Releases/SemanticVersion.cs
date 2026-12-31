using System.Globalization;
using System.Text.RegularExpressions;

namespace LuxOs.Panel.Releases;

/// <summary>
/// A release version, <c>major.minor.patch</c>; a tag with anything else, as <c>9.2.0-dev</c> or <c>latest</c>, is no release.
/// An image can write its release tags in a way of its own, whose numbers are in the groups of an expression
/// </summary>
/// <param name="Major">The major number</param>
/// <param name="Minor">The minor number</param>
/// <param name="Patch">The patch number</param>
public readonly partial record struct SemanticVersion(int Major, int Minor, int Patch) : IComparable<SemanticVersion>
{
    #region Public methods

    /// <summary>
    /// Reads a release version
    /// </summary>
    /// <param name="text">The text, as <c>0.4.0</c></param>
    /// <param name="version">The version read</param>
    /// <returns>Whether <paramref name="text"/> is a release version</returns>
    public static bool TryParse(string? text, out SemanticVersion version) => TryParse(text, Numbers(), out version);

    /// <summary>
    /// Reads the release version of a tag
    /// </summary>
    /// <param name="tag">The tag</param>
    /// <param name="releaseTags">The release tags, their numbers in groups: the major first, the build fourth</param>
    /// <param name="version">The version read</param>
    /// <returns>Whether <paramref name="tag"/> is a release tag</returns>
    public static bool TryParse(string? tag, Regex releaseTags, out SemanticVersion version)
    {
        version = default;
        Match match = releaseTags.Match(tag ?? string.Empty);
        if (!match.Success)
            return false;

        int[] numbers = new int[4];
        for (int index = 1; index < match.Groups.Count; index++)
        {
            string number = match.Groups[index].Value;
            if (!int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out numbers[index - 1]))
                return false;
        }
        version = new SemanticVersion(numbers[0], numbers[1], numbers[2]) { Build = numbers[3] };
        if (version.ToString() != tag)
            version = version with { Tag = tag };
        return true;
    }

    /// <summary>
    /// The release tags of most images: <c>major.minor.patch</c>
    /// </summary>
    /// <returns>The expression</returns>
    [GeneratedRegex(@"^([0-9]+)\.([0-9]+)\.([0-9]+)\z")]
    public static partial Regex Numbers();

    /// <summary>
    /// The highest release version among <paramref name="tags"/>
    /// </summary>
    /// <param name="tags">Tags, release versions or not</param>
    /// <param name="releaseTags">The release tags</param>
    /// <returns>The highest release version, or <see langword="null"/> when none is one</returns>
    public static SemanticVersion? Highest(IEnumerable<string> tags, Regex releaseTags)
    {
        SemanticVersion? highest = null;
        foreach (string tag in tags)
        {
            if (TryParse(tag, releaseTags, out SemanticVersion version)
                && (highest is null || version.CompareTo(highest.Value) > 0))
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
        if (minor != 0)
            return minor;

        int patch = this.Patch.CompareTo(other.Patch);
        return patch != 0 ? patch : this.Build.CompareTo(other.Build);
    }

    /// <inheritdoc />
    public override string ToString() =>
        this.Tag ?? string.Create(CultureInfo.InvariantCulture, $"{this.Major}.{this.Minor}.{this.Patch}");

    #endregion

    #region Properties

    /// <summary>
    /// The number of the build, for an image that releases more than one of a version
    /// </summary>
    public int Build { get; init; }

    /// <summary>
    /// The tag of the image, when it is not <c>major.minor.patch</c>
    /// </summary>
    public string? Tag { get; init; }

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
