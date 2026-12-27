using System.Net;
using LuxOs.Network;

namespace LuxOs.Installer.Tests;

public sealed class NetworkFileTests
{
    private static NetworkSettings Parse(string text) => NetworkFile.Parse(new StringReader(text));

    private static NetworkFileException Mistake(string text) => Assert.Throws<NetworkFileException>(() => Parse(text));

    [Fact]
    public void TheExampleFileIsTheEthernetWithDhcp()
    {
        NetworkSettings settings = NetworkFile.Read(Path.Combine(AppContext.BaseDirectory, "Samples", "network.txt.example"));

        Assert.Equal(NetworkSettings.Default, settings);
    }

    [Fact]
    public void WithoutTheFileTheNetworkIsTheEthernetWithDhcp()
    {
        Assert.Equal(NetworkSettings.Default, NetworkFile.Read(Path.Combine(AppContext.BaseDirectory, "missing", "network.txt")));
        Assert.Equal(NetworkSettings.Default, Parse(string.Empty));
    }

    [Fact]
    public void ReadsWifiWithDhcpAndEthernetWithAStaticAddress()
    {
        NetworkSettings settings = Parse("""
            # Home
            [WiFi]
            SSID = Home Network
            password=correct horse battery staple

            [ethernet]
              address = 192.168.1.50/24
              gateway = 192.168.1.1
              dns = 192.168.1.1, 1.1.1.1
            """);

        Assert.Equal("Home Network", settings.Wifi!.Ssid);
        Assert.Equal("correct horse battery staple", settings.Wifi.Password);
        Assert.Equal(WifiSecurity.Auto, settings.Wifi.Security);
        Assert.False(settings.Wifi.Hidden);
        Assert.Same(Addressing.Dhcp, settings.Wifi.Addressing);
        Assert.Equal(new StaticAddress(IPAddress.Parse("192.168.1.50"), 24), settings.Ethernet.Address);
        Assert.Equal(IPAddress.Parse("192.168.1.1"), settings.Ethernet.Gateway);
        Assert.Equal([IPAddress.Parse("192.168.1.1"), IPAddress.Parse("1.1.1.1")], settings.Ethernet.Dns);
    }

    [Fact]
    public void ReadsAnOpenNetworkWithAStaticAddressWithoutGatewayAndDns()
    {
        NetworkSettings settings = Parse("[wifi]\nssid = Cafe\naddress = 10.0.0.9/8\n");

        Assert.Null(settings.Wifi!.Password);
        Assert.Equal(WifiSecurity.Open, settings.Wifi.Security);
        Assert.Equal(new StaticAddress(IPAddress.Parse("10.0.0.9"), 8), settings.Wifi.Addressing.Address);
        Assert.Null(settings.Wifi.Addressing.Gateway);
        Assert.Empty(settings.Wifi.Addressing.Dns);
        Assert.Same(Addressing.Dhcp, settings.Ethernet);
    }

    [Fact]
    public void ReadsAFileWrittenOnWindows()
    {
        NetworkSettings settings = NetworkFile.Parse(new StreamReader(new MemoryStream("\uFEFF[wifi]\r\nssid = Home\r\npassword = 12345678\r\n"u8.ToArray())));

        Assert.Equal(new WifiNetwork("Home", WifiSecurity.Auto, "12345678", false, Addressing.Dhcp), settings.Wifi);
    }

    [Fact]
    public void QuotesKeepTheSpacesAndTheHashInsideAValue()
    {
        NetworkSettings settings = Parse("[wifi]\nssid = \" Home \"\npassword = pass#word = 1\n");

        Assert.Equal(" Home ", settings.Wifi!.Ssid);
        Assert.Equal("pass#word = 1", settings.Wifi.Password);
    }

    [Fact]
    public void AcceptsAHexKeyOf64Digits()
    {
        string key = new string('a', 32) + new string('0', 32);

        Assert.Equal(key, Parse($"[wifi]\nssid = x\npassword = {key}").Wifi!.Password);
    }

    [Theory]
    [InlineData("security = wpa3\nhidden = yes", WifiSecurity.Wpa3, true)]
    [InlineData("SECURITY = WPA3\nhidden = No", WifiSecurity.Wpa3, false)]
    [InlineData("security = auto", WifiSecurity.Auto, false)]
    [InlineData("hidden = yes", WifiSecurity.Auto, true)]
    public void ReadsTheSecurityAndAHiddenNetwork(string lines, WifiSecurity security, bool hidden)
    {
        WifiNetwork wifi = Parse($"[wifi]\nssid = Home\npassword = 12345678\n{lines}").Wifi!;

        Assert.Equal(security, wifi.Security);
        Assert.Equal(hidden, wifi.Hidden);
    }

    [Fact]
    public void ReadsAHiddenOpenNetwork()
    {
        Assert.Equal(new WifiNetwork("Cafe", WifiSecurity.Open, null, true, Addressing.Dhcp), Parse("[wifi]\nssid = Cafe\nsecurity = open\nhidden = yes").Wifi);
    }

    [Theory]
    [InlineData("ssid = Home", 1, "key outside a section")]
    [InlineData("[wlan]", 1, "unknown section [wlan]")]
    [InlineData("[wifi]\nssid = a\n[wifi]", 3, "section [wifi] is repeated")]
    [InlineData("[wifi]\nssid Home", 2, "expected key = value")]
    [InlineData("[ethernet]\nssid = Home", 2, "unknown key \"ssid\" in [ethernet]")]
    [InlineData("[wifi]\nssid = a\nSSID = b", 3, "key \"ssid\" is repeated")]
    [InlineData("\n[wifi]\npassword = 12345678", 2, "[wifi] requires the ssid")]
    [InlineData("[wifi]\nssid = 123456789012345678901234567890123", 2, "longer than 32 bytes")]
    [InlineData("[wifi]\nssid = a\npassword = short", 3, "8 to 63 printable ASCII")]
    [InlineData("[wifi]\nssid = a\npassword = è12345678", 3, "8 to 63 printable ASCII")]
    [InlineData("[wifi]\nssid = a\npassword = 12345678\nsecurity = wep", 4, "unknown security \"wep\"")]
    [InlineData("[wifi]\nssid = a\npassword = 12345678\nsecurity = open", 4, "an open network does not use a password")]
    [InlineData("[wifi]\nssid = a\nsecurity = wpa3", 3, "security wpa3 requires the network password")]
    [InlineData("[wifi]\nssid = a\nsecurity = auto", 3, "security auto requires the network password")]
    [InlineData("[wifi]\nssid = a\nsecurity = wpa3\npassword = short", 4, "8 to 63 printable ASCII")]
    [InlineData("[wifi]\nssid = a\nsecurity = wpa3\npassword = aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa00000000000000000000000000000000", 4, "8 to 63 printable ASCII")]
    [InlineData("[wifi]\nssid = a\nhidden = true", 3, "hidden is \"true\"; the values are yes and no")]
    [InlineData("[ethernet]\nhidden = yes", 2, "unknown key \"hidden\" in [ethernet]")]
    [InlineData("[ethernet]\ngateway = 192.168.1.1", 2, "gateway requires a static address")]
    [InlineData("[ethernet]\naddress = dhcp\ndns = 1.1.1.1", 3, "dns requires a static address")]
    [InlineData("[ethernet]\naddress = 192.168.1.50", 2, "neither dhcp nor an address with its prefix length")]
    [InlineData("[ethernet]\naddress = 192.168.1.50/33", 2, "neither dhcp nor an address with its prefix length")]
    [InlineData("[ethernet]\naddress = 192.168.1/24", 2, "\"192.168.1\" is not an IPv4 address")]
    [InlineData("[ethernet]\naddress = fd00::5/24", 2, "\"fd00::5\" is not an IPv4 address")]
    [InlineData("[ethernet]\naddress = 192.168.1.50/24\ngateway = router", 3, "\"router\" is not an IPv4 address")]
    [InlineData("[ethernet]\naddress = 192.168.1.50/24\ndns = 1.1.1.1, 8.8.8", 3, "\"8.8.8\" is not an IPv4 address")]
    public void NamesTheLineAndTheMistake(string text, int line, string mistake)
    {
        NetworkFileException exception = Mistake(text);

        Assert.Equal(line, exception.Line);
        Assert.StartsWith($"network.txt, line {line}: ", exception.Message);
        Assert.Contains(mistake, exception.Message);
    }
}
