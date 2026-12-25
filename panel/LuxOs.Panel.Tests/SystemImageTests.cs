using LuxOs.Panel.Releases;
using LuxOs.Panel.SystemImage;

namespace LuxOs.Panel.Tests;

/// <summary>
/// Lux OS: the version the host runs against the releases, the slots and the installation as RAUC reports them
/// </summary>
public sealed class SystemImageTests
{
    #region Constants

    /// <summary>
    /// <c>rauc status --output-format=json</c> of a system running from slot A, both slots good, the next boot from A
    /// </summary>
    private const string StatusOnA =
        """{"compatible":"luxos-x86-64","variant":null,"system_version":null,"booted":"A","boot_primary":"system.0","slots":[{"system.1":{"class":"system","device":"/dev/disk/by-partuuid/2f5c1e7a-02","type":"raw","bootname":"B","state":"inactive","parent":null,"mountpoint":null,"boot_status":"good"}},{"system.0":{"class":"system","device":"/dev/disk/by-partuuid/2f5c1e7a-01","type":"raw","bootname":"A","state":"booted","parent":null,"mountpoint":null,"boot_status":"good"}}]}""";

    #endregion

    #region Public methods

    [Theory]
    [InlineData("NAME=\"Lux OS\"\nID=luxos\nIMAGE_ID=luxos\nIMAGE_VERSION=0.9.0\n")]
    [InlineData("PRETTY_NAME=\"Lux OS\"\nIMAGE_VERSION=\"0.9.0\"\n")]
    [InlineData("# comment\nIMAGE_VERSION='0.9.0'")]
    public void ImageVersionIsReadFromOsRelease(string osRelease)
    {
        Assert.Equal(new SemanticVersion(0, 9, 0), OsRelease.ImageVersion(osRelease));
    }

    [Theory]
    [InlineData("NAME=\"Debian GNU/Linux\"\nVERSION_ID=\"13\"\n")]
    [InlineData("IMAGE_VERSION=0.9.0-dev\n")]
    public void SystemWithoutReleaseVersionHasNone(string osRelease)
    {
        Assert.Null(OsRelease.ImageVersion(osRelease));
    }

    [Fact]
    public void NewerReleaseComparesAfterTheInstalledVersion()
    {
        SemanticVersion installed = OsRelease.ImageVersion("IMAGE_VERSION=0.9.0")!.Value;

        Assert.True(installed < new SemanticVersion(0, 10, 0));
        Assert.False(installed < new SemanticVersion(0, 9, 0));
    }

    [Theory]
    [InlineData("luxos", "luxos-1.2.0.raucb")]
    [InlineData("luxos-rpi", "luxos-rpi-1.2.0.raucb")]
    public void ReleaseHandsOverItsBundleAndChecksums(string name, string bundle)
    {
        SystemRelease release = LuxOsReleases.Describe(Release("1.2.0", "luxos.iso", "luxos-1.2.0.raucb", "luxos-rpi-1.2.0.raucb", "SHA256SUMS"), name);

        Assert.Equal(bundle, release.BundleName);
        Assert.EndsWith($"/{bundle}", release.Bundle.AbsoluteUri);
        Assert.EndsWith("/SHA256SUMS", release.Checksums.AbsoluteUri);
    }

    [Fact]
    public void ReleaseWithoutBundleIsRejected()
    {
        Assert.Throws<InvalidOperationException>(() => LuxOsReleases.Describe(Release("1.2.0", "luxos.iso", "SHA256SUMS"), "luxos"));
    }

    [Fact]
    public void SlotsShowTheBootedAndTheOther()
    {
        SlotOverview slots = SlotOverview.Parse(StatusOnA);

        Assert.Equal(new SlotOverview("luxos-x86-64", "A", SlotHealth.Good, "B", SlotHealth.Good, false), slots);
    }

    [Fact]
    public void InstallationMovesTheNextBootToTheOtherSlot()
    {
        SlotOverview slots = SlotOverview.Parse(StatusOnA.Replace("\"boot_primary\":\"system.0\"", "\"boot_primary\":\"system.1\""));

        Assert.True(slots.RestartPending);
    }

    [Fact]
    public void OtherSlotThatFailedIsBad()
    {
        string status = """{"compatible":"luxos-x86-64","variant":null,"system_version":null,"booted":"B","boot_primary":"system.1","slots":[{"system.0":{"class":"system","device":"/dev/disk/by-partuuid/2f5c1e7a-01","type":"raw","bootname":"A","state":"inactive","parent":null,"mountpoint":null,"boot_status":"bad"}},{"system.1":{"class":"system","device":"/dev/disk/by-partuuid/2f5c1e7a-02","type":"raw","bootname":"B","state":"booted","parent":null,"mountpoint":null,"boot_status":"good"}}]}""";

        Assert.Equal(new SlotOverview("luxos-x86-64", "B", SlotHealth.Good, "A", SlotHealth.Bad, false), SlotOverview.Parse(status));
    }

    [Fact]
    public void InstallationReportsItsProgressAndItsFailure()
    {
        string[] output =
        [
            "installing", "  0% Installing", "  0% Determining slot states", " 20% Determining slot states done.", " 20% Checking bundle",
            " 20% Verifying signature", " 40% Verifying signature failed.", " 40% Checking bundle failed.", "100% Installing failed.",
            "LastError: Failed to check bundle identifier: Invalid identifier. Did you pass a valid RAUC bundle?", "idle",
        ];

        List<int> percents = [];
        string? cause = null;
        foreach (string line in output)
        {
            if (RaucInstallOutput.TryProgress(line, out int percent))
                percents.Add(percent);
            cause = RaucInstallOutput.Error(line) ?? cause;
        }

        Assert.Equal([0, 0, 20, 20, 20, 40, 40, 100], percents);
        Assert.Equal("Failed to check bundle identifier: Invalid identifier. Did you pass a valid RAUC bundle?", cause);
    }

    #endregion

    #region Private methods

    /// <summary>
    /// A release with its files
    /// </summary>
    /// <param name="version">The version</param>
    /// <param name="assets">The names of its files</param>
    /// <returns>The release</returns>
    private static GitHubRelease Release(string version, params string[] assets)
    {
        Assert.True(SemanticVersion.TryParse(version, out SemanticVersion parsed));
        return new GitHubRelease(parsed, assets.ToDictionary(
            asset => asset,
            asset => new Uri($"https://github.com/LuxHPA/luxos/releases/download/{version}/{asset}")));
    }

    #endregion
}
