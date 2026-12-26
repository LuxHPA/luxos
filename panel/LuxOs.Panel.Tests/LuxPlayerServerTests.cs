using LuxOs.Panel.Configuration;
using LuxOs.Panel.Player;
using Microsoft.Extensions.Options;

namespace LuxOs.Panel.Tests;

/// <summary>
/// The LuxDSP server of LuxPlayer: the addresses taken and what the unit of the player reads
/// </summary>
public sealed class LuxPlayerServerTests : IDisposable
{
    #region Fields

    /// <summary>
    /// The data root
    /// </summary>
    private readonly string _folder = Directory.CreateTempSubdirectory("lux-player-server-").FullName;

    /// <summary>
    /// The service manager
    /// </summary>
    private readonly PlayerUnit _units = new PlayerUnit();

    #endregion

    #region Public methods

    /// <inheritdoc />
    public void Dispose() => Directory.Delete(this._folder, true);

    /// <summary>
    /// An address is written as LuxPlayer reads it, and read back the same
    /// </summary>
    /// <param name="host">The host typed</param>
    /// <param name="port">The port typed</param>
    /// <param name="expected">The value of the option</param>
    [Theory]
    [InlineData(" luxdsp ", "8790", "luxdsp:8790")]
    [InlineData("lux-studio.local", " 9000 ", "lux-studio.local:9000")]
    [InlineData("192.168.20.5", "65535", "192.168.20.5:65535")]
    [InlineData("2001:DB8:0::5", "8790", "[2001:db8::5]:8790")]
    [InlineData("[2001:db8::5]", "1", "[2001:db8::5]:1")]
    public void AddressIsWrittenForThePlayer(string host, string port, string expected)
    {
        LuxDspAddress address = LuxDspAddress.Create(host, port)!;

        Assert.Equal(expected, address.ToString());
        Assert.Equal(address, LuxDspAddress.Parse(expected));
    }

    /// <summary>
    /// What the player would read otherwise, or could break the environment file, is refused
    /// </summary>
    /// <param name="host">The host typed</param>
    /// <param name="port">The port typed</param>
    [Theory]
    [InlineData("", "8790")]
    [InlineData("192.168.20", "8790")]
    [InlineData("192.168.20.300", "8790")]
    [InlineData("192.168.020.5", "8790")]
    [InlineData("20", "8790")]
    [InlineData("fe80::1%3", "8790")]
    [InlineData("[2001:db8::5]:9000", "8790")]
    [InlineData("2001:db8::5/64", "8790")]
    [InlineData("luxdsp:9000", "8790")]
    [InlineData("ws://luxdsp", "8790")]
    [InlineData("luxdsp -f /etc/passwd", "8790")]
    [InlineData("luxdsp\nLD_PRELOAD=x", "8790")]
    [InlineData("-l", "8790")]
    [InlineData("\"luxdsp", "8790")]
    [InlineData("luxdsp\\", "8790")]
    [InlineData("luxdsp", "")]
    [InlineData("luxdsp", "0")]
    [InlineData("luxdsp", "65536")]
    [InlineData("luxdsp", "+80")]
    [InlineData("luxdsp", "80 -l")]
    public void OtherTextIsRefused(string host, string port)
    {
        Assert.Null(LuxDspAddress.Create(host, port));
    }

    /// <summary>
    /// The unit reads the address from its environment file, there with an address only, and a player that runs restarts
    /// when the server changes
    /// </summary>
    /// <returns>A task that completes with the test</returns>
    [Fact]
    public async Task ChangeRestartsARunningPlayer()
    {
        string file = Path.Combine(this._folder, "luxplayer.env");
        LuxPlayerServer server = new LuxPlayerServer(this._units, Options.Create(new PanelOptions { DataRoot = this._folder }));
        LuxDspAddress address = LuxDspAddress.Create("192.168.20.5", "9000")!;

        await server.SetAsync(null);
        Assert.Equal(0, this._units.Restarts);

        await server.SetAsync(address);
        await server.SetAsync(address);
        Assert.Equal("LUXPLAYER_OPTIONS=-w 192.168.20.5:9000\n", await File.ReadAllTextAsync(file));
        Assert.Equal(address, server.Address);
        Assert.Equal(1, this._units.Restarts);

        this._units.State = UnitState.Inactive;
        await server.SetAsync(null);
        Assert.False(File.Exists(file));
        Assert.Null(server.Address);
        Assert.Equal(1, this._units.Restarts);
    }

    #endregion

    #region Nested types

    /// <summary>
    /// A service manager with the unit of the player, which counts its restarts
    /// </summary>
    private sealed class PlayerUnit : IUnitManager
    {
        /// <summary>
        /// The state of the unit
        /// </summary>
        public UnitState State { get; set; } = UnitState.Active;

        /// <summary>
        /// How many times the unit restarted
        /// </summary>
        public int Restarts { get; private set; }

        /// <inheritdoc />
        public Task<UnitState> StateAsync(string unit) => Task.FromResult(this.State);

        /// <inheritdoc />
        public Task RestartAsync(string unit)
        {
            this.Restarts++;
            return Task.CompletedTask;
        }

        /// <inheritdoc />
        public Task StopAsync(string unit) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task ReloadAsync() => throw new NotSupportedException();

        /// <inheritdoc />
        public Task EnableAsync(string unit) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task DisableAsync(string unit) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task<UnitUsage?> UsageAsync(string unit) => throw new NotSupportedException();
    }

    #endregion
}
