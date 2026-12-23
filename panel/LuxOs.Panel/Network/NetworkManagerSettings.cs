using System.Buffers.Binary;
using System.Net;
using System.Text;
using LuxOs.Panel.HostSystem;
using Tmds.DBus.Protocol;

namespace LuxOs.Panel.Network;

/// <summary>
/// The network of the host through NetworkManager on the system bus. A change of an Ethernet interface rewrites the
/// connection it runs, or creates one; a Wi-Fi network joined gets a connection of its own, kept by NetworkManager with
/// its password
/// </summary>
/// <param name="bus">The system bus of the host</param>
public sealed class NetworkManagerSettings(SystemBus bus) : INetworkSettings
{
    #region Constants

    /// <summary>
    /// The service, its main object and its main interface
    /// </summary>
    private const string Service = "org.freedesktop.NetworkManager";

    /// <summary>
    /// The main object of NetworkManager
    /// </summary>
    private const string ManagerPath = "/org/freedesktop/NetworkManager";

    /// <summary>
    /// The interface of a device
    /// </summary>
    private const string DeviceInterface = Service + ".Device";

    /// <summary>
    /// The interface of a Wi-Fi device
    /// </summary>
    private const string WirelessInterface = Service + ".Device.Wireless";

    /// <summary>
    /// The interface of an access point
    /// </summary>
    private const string AccessPointInterface = Service + ".AccessPoint";

    /// <summary>
    /// The interface of an IPv4 configuration
    /// </summary>
    private const string Ip4ConfigInterface = Service + ".IP4Config";

    /// <summary>
    /// The interface of an active connection
    /// </summary>
    private const string ActiveInterface = Service + ".Connection.Active";

    /// <summary>
    /// The interface of a saved connection
    /// </summary>
    private const string ConnectionInterface = Service + ".Settings.Connection";

    /// <summary>
    /// The type of an Ethernet device
    /// </summary>
    private const uint EthernetType = 1;

    /// <summary>
    /// The type of a Wi-Fi device
    /// </summary>
    private const uint WifiType = 2;

    /// <summary>
    /// The state of a device that is connected
    /// </summary>
    private const uint DeviceActivated = 100;

    /// <summary>
    /// The state of an active connection that is up
    /// </summary>
    private const uint ConnectionActivated = 2;

    /// <summary>
    /// The <c>multi-connect</c> of a profile active on any number of interfaces at once
    /// </summary>
    private const int MultiConnectMultiple = 3;

    /// <summary>
    /// The state of an active connection that went down
    /// </summary>
    private const uint ConnectionDeactivated = 4;

    /// <summary>
    /// The object path that stands for no object
    /// </summary>
    private const string NoObject = "/";

    /// <summary>
    /// The flag of an access point that asks for privacy
    /// </summary>
    private const uint PrivacyFlag = 0x1;

    /// <summary>
    /// The flag of the WPA and RSN security of an access point that takes a pre-shared key
    /// </summary>
    private const uint PskFlag = 0x100;

    /// <summary>
    /// The flag of the RSN security of an access point that takes SAE, the key exchange of WPA3
    /// </summary>
    private const uint SaeFlag = 0x400;

    #endregion

    #region Static fields

    /// <summary>
    /// How long a connection has to come up
    /// </summary>
    private static readonly TimeSpan s_activation = TimeSpan.FromSeconds(45);

    /// <summary>
    /// How long a scan has to find the networks
    /// </summary>
    private static readonly TimeSpan s_scan = TimeSpan.FromSeconds(4);

    #endregion

    #region Public methods

    /// <inheritdoc />
    public async Task<IReadOnlyList<HostInterface>> InterfacesAsync(CancellationToken cancellation)
    {
        List<HostInterface> interfaces = [];
        foreach ((string path, Dictionary<string, VariantValue> device) in await this.DevicesAsync())
        {
            NetworkKind kind = device["DeviceType"].GetUInt32() == WifiType ? NetworkKind.WiFi : NetworkKind.Ethernet;
            bool connected = device["State"].GetUInt32() == DeviceActivated;
            Addressing? addressing = null;
            List<InterfaceAddress> addresses = [];
            IPAddress? gateway = null;
            List<IPAddress> dns = [];
            string? ssid = null;
            if (connected)
            {
                Dictionary<string, VariantValue> config = await bus.PropertiesAsync(Service, device["Ip4Config"].GetObjectPathAsString(), Ip4ConfigInterface);
                addresses.AddRange(Entries(config["AddressData"]).Select(entry => new InterfaceAddress(IPAddress.Parse(entry["address"].GetString()), (int)entry["prefix"].GetUInt32())));
                gateway = config["Gateway"].GetString() is { Length: > 0 } router ? IPAddress.Parse(router) : null;
                dns.AddRange(Entries(config["NameserverData"]).Select(entry => IPAddress.Parse(entry["address"].GetString())));

                Dictionary<string, Dictionary<string, VariantValue>> settings = await this.SettingsAsync(await this.ConnectionOfAsync(device["ActiveConnection"].GetObjectPathAsString()));
                addressing = settings["ipv4"]["method"].GetString() == "manual" ? Network.Addressing.Static : Network.Addressing.Automatic;
                if (kind == NetworkKind.WiFi)
                {
                    string accessPoint = (await bus.PropertyAsync(Service, path, WirelessInterface, "ActiveAccessPoint")).GetObjectPathAsString();
                    ssid = accessPoint == NoObject ? null : Ssid(await bus.PropertyAsync(Service, accessPoint, AccessPointInterface, "Ssid"));
                }
            }
            interfaces.Add(new HostInterface(device["Interface"].GetString(), kind, connected, addressing, addresses, gateway, dns, ssid));
        }
        return interfaces.OrderBy(entry => entry.Kind).ThenBy(entry => entry.Interface, StringComparer.Ordinal).ToList();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<WifiNetwork>> ScanAsync(string interfaceName, CancellationToken cancellation)
    {
        string device = await this.DeviceAsync(interfaceName);
        try
        {
            await bus.CallAsync(new BusCall(Service, device, WirelessInterface, "RequestScan"), "a{sv}", (ref MessageWriter writer) => writer.WriteDictionary(new Dictionary<string, VariantValue>()));
            await Task.Delay(s_scan, cancellation);
        }
        catch (DBusErrorReplyException error) when (error.ErrorName == Service + ".Device.NotAllowed")
        {
            // A scan ran moments ago: its networks are fresh
        }

        ObjectPath[] points = await bus.CallAsync(
            new BusCall(Service, device, WirelessInterface, "GetAllAccessPoints"),
            string.Empty,
            static (ref MessageWriter _) => { },
            static (Message reply, object? _) => reply.GetBodyReader().ReadArrayOfObjectPath());
        List<WifiNetwork> networks = [];
        foreach (ObjectPath point in points)
        {
            Dictionary<string, VariantValue> properties = await bus.PropertiesAsync(Service, point.ToString(), AccessPointInterface);
            string ssid = Ssid(properties["Ssid"]);
            if (ssid.Length == 0)
                continue;
            WifiSecurity security = Security(properties["Flags"].GetUInt32(), properties["WpaFlags"].GetUInt32(), properties["RsnFlags"].GetUInt32());
            networks.Add(new WifiNetwork(ssid, properties["Strength"].GetByte(), security));
        }
        return networks
            .GroupBy(network => network.Ssid, StringComparer.Ordinal)
            .Select(group => group.MaxBy(network => network.Strength)!)
            .OrderByDescending(network => network.Strength)
            .ToList();
    }

    /// <inheritdoc />
    public async Task<IPAddress> ApplyAsync(NetworkChange change, CancellationToken cancellation)
    {
        string device = await this.DeviceAsync(change.Interface);
        string active;
        string current = (await bus.PropertyAsync(Service, device, DeviceInterface, "ActiveConnection")).GetObjectPathAsString();
        string? connection = change.Kind == NetworkKind.Ethernet && current != NoObject ? await this.ConnectionOfAsync(current) : null;
        Dictionary<string, Dictionary<string, VariantValue>>? settings = connection is null ? null : await this.SettingsAsync(connection);
        // The profile of the image that every wired interface shares stays as it is: the interface gets a profile of its own
        if (connection is not null && settings is not null
            && !(settings["connection"].TryGetValue("multi-connect", out VariantValue shared) && shared.GetInt32() == MultiConnectMultiple))
        {
            settings["ipv4"] = Ipv4(change.Static);
            await bus.CallAsync(new BusCall(Service, connection, ConnectionInterface, "Update"), "a{sa{sv}}", (ref MessageWriter writer) => WriteSettings(ref writer, settings));
            active = await bus.CallAsync(
                new BusCall(Service, ManagerPath, Service, "ActivateConnection"),
                "ooo",
                (ref MessageWriter writer) =>
                {
                    writer.WriteObjectPath(connection);
                    writer.WriteObjectPath(device);
                    writer.WriteObjectPath(NoObject);
                },
                static (Message reply, object? _) => reply.GetBodyReader().ReadObjectPathAsString());
        }
        else
        {
            Dictionary<string, Dictionary<string, VariantValue>> created = NewConnection(change);
            active = await bus.CallAsync(
                new BusCall(Service, ManagerPath, Service, "AddAndActivateConnection"),
                "a{sa{sv}}oo",
                (ref MessageWriter writer) =>
                {
                    WriteSettings(ref writer, created);
                    writer.WriteObjectPath(device);
                    writer.WriteObjectPath(NoObject);
                },
                static (Message reply, object? _) =>
                {
                    Reader reader = reply.GetBodyReader();
                    reader.ReadObjectPathAsString();
                    return reader.ReadObjectPathAsString();
                });
        }

        await this.WaitActivatedAsync(active, cancellation);
        string config = (await bus.PropertyAsync(Service, device, DeviceInterface, "Ip4Config")).GetObjectPathAsString();
        VariantValue addresses = await bus.PropertyAsync(Service, config, Ip4ConfigInterface, "AddressData");
        return IPAddress.Parse(Entries(addresses).First()["address"].GetString());
    }

    #endregion

    #region Private methods

    /// <summary>
    /// The Ethernet and Wi-Fi devices, with their properties
    /// </summary>
    /// <returns>The devices, by object path</returns>
    private async Task<IReadOnlyList<(string Path, Dictionary<string, VariantValue> Properties)>> DevicesAsync()
    {
        ObjectPath[] paths = await bus.CallAsync(
            new BusCall(Service, ManagerPath, Service, "GetDevices"),
            string.Empty,
            static (ref MessageWriter _) => { },
            static (Message reply, object? _) => reply.GetBodyReader().ReadArrayOfObjectPath());
        List<(string, Dictionary<string, VariantValue>)> devices = [];
        foreach (ObjectPath path in paths)
        {
            Dictionary<string, VariantValue> properties = await bus.PropertiesAsync(Service, path.ToString(), DeviceInterface);
            if (properties["DeviceType"].GetUInt32() is EthernetType or WifiType)
                devices.Add((path.ToString(), properties));
        }
        return devices;
    }

    /// <summary>
    /// The object of a device by the name of its interface
    /// </summary>
    /// <param name="interfaceName">The interface</param>
    /// <returns>The object path</returns>
    private Task<string> DeviceAsync(string interfaceName) =>
        bus.CallAsync(
            new BusCall(Service, ManagerPath, Service, "GetDeviceByIpIface"),
            "s",
            (ref MessageWriter writer) => writer.WriteString(interfaceName),
            static (Message reply, object? _) => reply.GetBodyReader().ReadObjectPathAsString());

    /// <summary>
    /// The saved connection an active connection runs
    /// </summary>
    /// <param name="active">The active connection</param>
    /// <returns>The object path of the saved connection</returns>
    private async Task<string> ConnectionOfAsync(string active) =>
        (await bus.PropertyAsync(Service, active, ActiveInterface, "Connection")).GetObjectPathAsString();

    /// <summary>
    /// The settings of a saved connection, without its secrets
    /// </summary>
    /// <param name="connection">The saved connection</param>
    /// <returns>The settings, by group and name</returns>
    private Task<Dictionary<string, Dictionary<string, VariantValue>>> SettingsAsync(string connection) =>
        bus.CallAsync(
            new BusCall(Service, connection, ConnectionInterface, "GetSettings"),
            string.Empty,
            static (ref MessageWriter _) => { },
            static (Message reply, object? _) =>
            {
                Reader reader = reply.GetBodyReader();
                Dictionary<string, Dictionary<string, VariantValue>> settings = [];
                ArrayEnd end = reader.ReadDictionaryStart();
                while (reader.HasNext(end))
                {
                    string group = reader.ReadString();
                    settings[group] = reader.ReadDictionaryOfStringToVariantValue();
                }
                return settings;
            });

    /// <summary>
    /// Waits for an active connection to come up
    /// </summary>
    /// <param name="active">The active connection</param>
    /// <param name="cancellation">Cancels the wait</param>
    /// <returns>A task that completes when the connection is up</returns>
    /// <exception cref="InvalidOperationException">The connection went down, or did not come up in time</exception>
    private async Task WaitActivatedAsync(string active, CancellationToken cancellation)
    {
        using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        limit.CancelAfter(s_activation);
        while (true)
        {
            uint state;
            try
            {
                state = (await bus.PropertyAsync(Service, active, ActiveInterface, "State")).GetUInt32();
            }
            catch (DBusErrorReplyException)
            {
                // NetworkManager removes an active connection that failed
                state = ConnectionDeactivated;
            }
            if (state == ConnectionActivated)
                return;
            if (state == ConnectionDeactivated)
                throw new InvalidOperationException("the connection did not come up");
            await Task.Delay(500, limit.Token);
        }
    }

    /// <summary>
    /// How an access point is secured, from its flags: a pre-shared key is WPA, also beside SAE, since NetworkManager
    /// lets such a connection use WPA3 where the access point and the card take it; SAE alone is WPA3
    /// </summary>
    /// <param name="flags">Its <c>Flags</c></param>
    /// <param name="wpaFlags">Its <c>WpaFlags</c></param>
    /// <param name="rsnFlags">Its <c>RsnFlags</c></param>
    /// <returns>Its security</returns>
    internal static WifiSecurity Security(uint flags, uint wpaFlags, uint rsnFlags)
    {
        if (((wpaFlags | rsnFlags) & PskFlag) != 0)
            return WifiSecurity.Wpa;
        if ((rsnFlags & SaeFlag) != 0)
            return WifiSecurity.Wpa3;
        return (flags & PrivacyFlag) != 0 || wpaFlags != 0 || rsnFlags != 0 ? WifiSecurity.Wpa : WifiSecurity.Open;
    }

    /// <summary>
    /// The settings of a new connection for a change
    /// </summary>
    /// <param name="change">The change</param>
    /// <returns>The settings, by group and name</returns>
    internal static Dictionary<string, Dictionary<string, VariantValue>> NewConnection(NetworkChange change)
    {
        Dictionary<string, Dictionary<string, VariantValue>> settings = new Dictionary<string, Dictionary<string, VariantValue>>
        {
            ["connection"] = new Dictionary<string, VariantValue>
            {
                ["id"] = change.Ssid ?? change.Interface,
                ["type"] = change.Kind == NetworkKind.WiFi ? "802-11-wireless" : "802-3-ethernet",
                ["interface-name"] = change.Interface,
                ["autoconnect"] = true,
            },
            ["ipv4"] = Ipv4(change.Static),
            ["ipv6"] = new Dictionary<string, VariantValue> { ["method"] = "auto" },
        };
        if (change.Kind == NetworkKind.WiFi)
        {
            settings["802-11-wireless"] = new Dictionary<string, VariantValue>
            {
                ["ssid"] = VariantValue.Array(Encoding.UTF8.GetBytes(change.Ssid!)),
                ["mode"] = "infrastructure",
                ["hidden"] = change.Hidden,
            };
            if (change.Security != WifiSecurity.Open)
            {
                settings["802-11-wireless-security"] = new Dictionary<string, VariantValue>
                {
                    ["key-mgmt"] = change.Security == WifiSecurity.Wpa3 ? "sae" : "wpa-psk",
                    ["psk"] = change.Password ?? string.Empty,
                };
            }
        }
        return settings;
    }

    /// <summary>
    /// The IPv4 group of the settings of a connection
    /// </summary>
    /// <param name="addressing">The static setting, or <see langword="null"/> for DHCP</param>
    /// <returns>The group</returns>
    private static Dictionary<string, VariantValue> Ipv4(StaticAddressing? addressing)
    {
        if (addressing is null)
            return new Dictionary<string, VariantValue> { ["method"] = "auto" };

        Array<Dict<string, VariantValue>> addresses =
        [
            new Dict<string, VariantValue>
            {
                { "address", addressing.Address.Address.ToString() },
                { "prefix", (uint)addressing.Address.PrefixLength },
            },
        ];
        return new Dictionary<string, VariantValue>
        {
            ["method"] = "manual",
            ["address-data"] = addresses.AsVariantValue(),
            ["gateway"] = addressing.Gateway.ToString(),
            // NetworkManager takes the name servers as numbers in the order of the network
            ["dns"] = VariantValue.Array(addressing.Dns.Select(server => BinaryPrimitives.ReadUInt32LittleEndian(server.GetAddressBytes())).ToArray()),
        };
    }

    /// <summary>
    /// Writes the settings of a connection as <c>a{sa{sv}}</c>
    /// </summary>
    /// <param name="writer">The writer of the message</param>
    /// <param name="settings">The settings, by group and name</param>
    private static void WriteSettings(ref MessageWriter writer, Dictionary<string, Dictionary<string, VariantValue>> settings)
    {
        ArrayStart groups = writer.WriteDictionaryStart();
        foreach ((string group, Dictionary<string, VariantValue> values) in settings)
        {
            writer.WriteDictionaryEntryStart();
            writer.WriteString(group);
            writer.WriteDictionary(values);
        }
        writer.WriteDictionaryEnd(groups);
    }

    /// <summary>
    /// The entries of a property of type <c>aa{sv}</c>
    /// </summary>
    /// <param name="value">The property</param>
    /// <returns>The entries, each by name</returns>
    private static IEnumerable<Dictionary<string, VariantValue>> Entries(VariantValue value) =>
        Enumerable.Range(0, value.Count).Select(index => value.GetItem(index).GetDictionary<string, VariantValue>());

    /// <summary>
    /// The name of a Wi-Fi network from its bytes
    /// </summary>
    /// <param name="value">The <c>Ssid</c> property</param>
    /// <returns>The name</returns>
    private static string Ssid(VariantValue value) => Encoding.UTF8.GetString(value.GetArray<byte>());

    #endregion
}
