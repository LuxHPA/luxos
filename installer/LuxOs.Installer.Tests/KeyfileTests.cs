using System.Net;
using System.Runtime.Versioning;
using System.Text.RegularExpressions;
using LuxOs.Installer.Network;

namespace LuxOs.Installer.Tests;

public sealed partial class KeyfileTests
{
    private const string Uuid = "uuid=00000000-0000-0000-0000-000000000000";

    [GeneratedRegex("^uuid=[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$", RegexOptions.Multiline)]
    private static partial Regex UuidLine();

    private static string Text(Keyfile keyfile) => UuidLine().Replace(keyfile.Content, Uuid);

    private static string Ssid(string ssid) =>
        Keyfile.Wifi(new WifiNetwork(ssid, WifiSecurity.Open, null, false, Addressing.Dhcp)).Content.Split('\n').Single(line => line.StartsWith("ssid=", StringComparison.Ordinal))[5..];

    [Fact]
    public void WritesTheEthernetWithDhcp()
    {
        Keyfile keyfile = NetworkSettings.Default.Keyfiles().Single();

        Assert.Equal("ethernet.nmconnection", keyfile.FileName);
        Assert.Equal($"""
            [connection]
            id=Ethernet
            {Uuid}
            type=ethernet
            autoconnect=true

            [ethernet]

            [ipv4]
            method=auto

            [ipv6]
            method=auto

            """.ReplaceLineEndings("\n"), Text(keyfile));
    }

    [Fact]
    public void WritesTheEthernetWithAStaticAddress()
    {
        Addressing addressing = new Addressing(new StaticAddress(IPAddress.Parse("192.168.1.50"), 24), IPAddress.Parse("192.168.1.1"), [IPAddress.Parse("192.168.1.1"), IPAddress.Parse("1.1.1.1")]);

        Assert.Equal($"""
            [connection]
            id=Ethernet
            {Uuid}
            type=ethernet
            autoconnect=true

            [ethernet]

            [ipv4]
            method=manual
            address1=192.168.1.50/24,192.168.1.1
            dns=192.168.1.1;1.1.1.1;

            [ipv6]
            method=auto

            """.ReplaceLineEndings("\n"), Text(Keyfile.Ethernet(addressing)));
    }

    [Fact]
    public void WritesAStaticAddressWithoutGatewayAndDns()
    {
        Addressing addressing = new Addressing(new StaticAddress(IPAddress.Parse("10.0.0.9"), 8), null, []);

        Assert.Contains("\n[ipv4]\nmethod=manual\naddress1=10.0.0.9/8\n\n[ipv6]\n", Keyfile.Ethernet(addressing).Content);
    }

    [Fact]
    public void WritesTheWifiWithWpaAfterTheEthernet()
    {
        NetworkSettings settings = new NetworkSettings(Addressing.Dhcp, new WifiNetwork("Home", WifiSecurity.Auto, "correct horse battery staple", false, Addressing.Dhcp));

        IReadOnlyList<Keyfile> keyfiles = settings.Keyfiles();

        Assert.Equal(["ethernet.nmconnection", "wifi.nmconnection"], keyfiles.Select(keyfile => keyfile.FileName));
        Assert.Equal($"""
            [connection]
            id=Home
            {Uuid}
            type=wifi
            autoconnect=true

            [wifi]
            mode=infrastructure
            ssid=Home

            [wifi-security]
            key-mgmt=wpa-psk
            psk=correct horse battery staple

            [ipv4]
            method=auto

            [ipv6]
            method=auto

            """.ReplaceLineEndings("\n"), Text(keyfiles[1]));
    }

    [Fact]
    public void WritesAnOpenNetworkWithoutSecurity()
    {
        string content = Keyfile.Wifi(new WifiNetwork("Cafe", WifiSecurity.Open, null, false, Addressing.Dhcp)).Content;

        Assert.DoesNotContain("wifi-security", content);
        Assert.DoesNotContain("psk", content);
    }

    [Fact]
    public void WritesAHiddenWpa3NetworkWithSae()
    {
        string content = Keyfile.Wifi(new WifiNetwork("Home", WifiSecurity.Wpa3, "correct horse battery staple", true, Addressing.Dhcp)).Content;

        Assert.Contains("\nssid=Home\nhidden=true\n\n[wifi-security]\nkey-mgmt=sae\npsk=correct horse battery staple\n", content);
    }

    [Theory]
    [InlineData("Home", "Home")]
    [InlineData(" Home ", @"\sHome\s")]
    [InlineData(@"a\b", @"a\\b")]
    [InlineData("a;b", "97;59;98;")]
    [InlineData("1234", "49;50;51;52;")]
    [InlineData("Casa è", "67;97;115;97;32;195;168;")]
    public void WritesTheSsidAsNetworkManagerReadsIt(string ssid, string value)
    {
        Assert.Equal(value, Ssid(ssid));
    }

    [Fact]
    public void EscapesThePassword()
    {
        string content = Keyfile.Wifi(new WifiNetwork("x", WifiSecurity.Auto, @" pa\ss; ", false, Addressing.Dhcp)).Content;

        Assert.Contains("\npsk=\\spa\\\\ss;\\s\n", content);
    }

    [Fact]
    public void GivesEveryConnectionItsOwnUuid()
    {
        Assert.NotEqual(Keyfile.Ethernet(Addressing.Dhcp).Content, Keyfile.Ethernet(Addressing.Dhcp).Content);
    }

    [Fact]
    [UnsupportedOSPlatform("windows")]
    public async Task WritesTheFileReadableByItsOwnerOnly()
    {
        string folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "system-connections");
        try
        {
            Keyfile keyfile = Keyfile.Ethernet(Addressing.Dhcp);
            await keyfile.WriteAsync(folder, CancellationToken.None);

            string path = Path.Combine(folder, "ethernet.nmconnection");
            Assert.Equal(keyfile.Content, File.ReadAllText(path));
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(folder)!, recursive: true);
        }
    }
}
