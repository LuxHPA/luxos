using LuxOs.Panel.Configuration;
using LuxOs.Panel.Storage;

namespace LuxOs.Panel.Tests;

/// <summary>
/// The share of the music on the home network, writable in its sources only
/// </summary>
public sealed class MusicShareTests
{
    #region Public methods

    /// <summary>
    /// Samba serves the folder where the host shows the music read only outside the sources, and nothing while that
    /// folder is not mounted
    /// </summary>
    [Fact]
    public void ShareIsWritableInItsSourcesOnly()
    {
        PanelOptions options = new PanelOptions();
        string share = SambaConfig.Text("music", options.MusicSharePath, "/var/lib/lux/samba/passdb.tdb").Split("[Music]")[1];
        MusicMount view = MusicMount.ForSharing(options.MusicPath, options.MusicSharePath);
        string unit = view.UnitText("Lux OS music share");

        Assert.Contains("path = /run/lux/share\n", share);
        Assert.Contains("root preexec = mountpoint -q /run/lux/share\n", share);
        Assert.Contains("root preexec close = yes\n", share);
        Assert.Equal("run-lux-share.mount", view.Unit);
        Assert.Contains("What=/srv/music\nWhere=/run/lux/share\nType=none\nOptions=nofail,rbind,ro,rslave\n", unit);
        Assert.Equal("What=/srv/music/system-disk\nWhere=/srv/music/system-disk\nType=none\nOptions=nofail,bind\n",
            string.Concat(MusicMount.ForSystemFolder("/srv/music/system-disk").UnitText("x").Split('\n').Skip(4).Take(4).Select(line => line + "\n")));
    }

    #endregion
}
