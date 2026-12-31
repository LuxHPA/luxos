using LuxOs.Panel.Releases;

namespace LuxOs.Panel.Tests;

/// <summary>
/// The version available is the highest release tag, compared number by number
/// </summary>
public sealed class SemanticVersionTests
{
    #region Public methods

    [Fact]
    public void NumbersCompareAsNumbers()
    {
        Assert.True(Parse("0.10.0") > Parse("0.9.9"));
        Assert.True(Parse("1.0.0") > Parse("0.99.99"));
        Assert.True(Parse("2.10.2") > Parse("2.10.1"));
    }

    [Theory]
    [InlineData("latest")]
    [InlineData("9.2.0-dev")]
    [InlineData("2.10")]
    [InlineData("v0.4.0")]
    [InlineData("2.10.2-alpine")]
    public void TagThatIsNoReleaseIsRejected(string tag)
    {
        Assert.False(SemanticVersion.TryParse(tag, out _));
    }

    [Fact]
    public void HighestSkipsTagsThatAreNoRelease()
    {
        Assert.Equal(Parse("9.2.0"), SemanticVersion.Highest(["latest", "stable", "9.1.2", "9.2.0", "9.3.0-dev", "dev"], SemanticVersion.Numbers()));
        Assert.Null(SemanticVersion.Highest(["latest", "dev"], SemanticVersion.Numbers()));
    }

    #endregion

    #region Private methods

    /// <summary>
    /// A version known to be valid
    /// </summary>
    /// <param name="text">The version</param>
    /// <returns>The version read</returns>
    private static SemanticVersion Parse(string text)
    {
        Assert.True(SemanticVersion.TryParse(text, out SemanticVersion version));
        return version;
    }

    #endregion
}
