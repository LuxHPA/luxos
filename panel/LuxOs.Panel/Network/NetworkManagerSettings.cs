using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;
using LuxOs.Panel.HostSystem;
using Tmds.DBus.Protocol;

namespace LuxOs.Panel.Network;

/// <summary>
/// The network of the host through NetworkManager on the system bus. A change of an Ethernet interface rewrites the
/// connection it runs, or creates one. The Wi-Fi network has two connections, kept by NetworkManager with its password:
/// one for the card chosen, by its hardware address, and a spare one for any other card, which the dispatcher script of
/// the image keeps down while the first is up. A checkpoint of NetworkManager takes a change that fails back
/// </summary>
/// <param name="bus">The system bus of the host</param>
/// <param name="shell">The programs of the host</param>
public sealed class NetworkManagerSettings(SystemBus bus, HostShell shell) : INetworkSettings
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
    /// The object of the saved connections, and its interface
    /// </summary>
    private const string SettingsPath = ManagerPath + "/Settings";

    /// <summary>
    /// The interface of the object of the saved connections
    /// </summary>
    private const string SettingsInterface = Service + ".Settings";

    /// <summary>
    /// The connection of the Wi-Fi card chosen; the dispatcher script <c>80-lux-wifi</c> knows it by this id
    /// </summary>
    internal const string ChosenWifi = "0d9b6c1e-52a7-4f43-8a4e-7c1b5e2f9a10";

    /// <summary>
    /// The connection of the other Wi-Fi cards, for when the one chosen is missing; the dispatcher script knows it too
    /// </summary>
    internal const string SpareWifi = "0d9b6c1e-52a7-4f43-8a4e-7c1b5e2f9a11";

    /// <summary>
    /// The group of the Wi-Fi settings of a connection, which is also its type
    /// </summary>
    private const string WifiGroup = "802-11-wireless";

    /// <summary>
    /// The group of the security of a Wi-Fi connection
    /// </summary>
    private const string WifiSecurityGroup = "802-11-wireless-security";

    /// <summary>
    /// The flags of a checkpoint that takes the place of an earlier one and deletes, when taken back, the connections
    /// created since
    /// </summary>
    private const uint CheckpointFlags = 0x1 | 0x2;

    /// <summary>
    /// The flag of an entry of the ARP table that has an answer
    /// </summary>
    private const int ArpComplete = 0x2;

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
    /// How long the gateway of a static address has to answer
    /// </summary>
    private static readonly TimeSpan s_gateway = TimeSpan.FromSeconds(10);

    /// <summary>
    /// When NetworkManager takes a change back by itself, if the panel stopped before its end
    /// </summary>
    private static readonly TimeSpan s_checkpoint = TimeSpan.FromSeconds(90);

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
            WifiNetwork? wifi = null;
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
                    wifi = accessPoint == NoObject ? null : NetworkOf(await bus.PropertiesAsync(Service, accessPoint, AccessPointInterface));
                }
            }
            interfaces.Add(new HostInterface(device["Interface"].GetString(), kind, connected, addressing, addresses, gateway, dns, wifi, await this.ModelAsync(device["Udi"].GetString())));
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
            WifiNetwork network = NetworkOf(await bus.PropertiesAsync(Service, point.ToString(), AccessPointInterface));
            if (network.Ssid.Length > 0)
                networks.Add(network);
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
        string checkpoint = await this.CheckpointAsync(device);
        try
        {
            string active = change.Kind == NetworkKind.WiFi ? await this.ActivateWifiAsync(device, change) : await this.ActivateEthernetAsync(device, change);
            await this.WaitActivatedAsync(active, cancellation);
            if (change.Static is StaticAddressing addressing)
                await ReachAsync(change.Interface, addressing.Gateway, cancellation);
        }
        catch
        {
            await this.CallAsync(ManagerPath, Service, "CheckpointRollback", checkpoint);
            throw;
        }
        await this.CallAsync(ManagerPath, Service, "CheckpointDestroy", checkpoint);

        if (change.Kind == NetworkKind.WiFi)
            await this.SaveSpareWifiAsync();
        string config = (await bus.PropertyAsync(Service, device, DeviceInterface, "Ip4Config")).GetObjectPathAsString();
        VariantValue addresses = await bus.PropertyAsync(Service, config, Ip4ConfigInterface, "AddressData");
        return IPAddress.Parse(Entries(addresses).First()["address"].GetString());
    }

    /// <inheritdoc />
    public async Task ForgetWifiAsync()
    {
        // The spare connection goes first, or it would come up when the one of the card chosen goes down
        foreach (SavedConnection connection in (await this.WifiConnectionsAsync()).OrderBy(connection => connection.Id == ChosenWifi))
            await this.DeleteAsync(connection);
    }

    #endregion

    #region Private methods

    /// <summary>
    /// Takes a checkpoint of an interface and of the Wi-Fi interfaces, to which NetworkManager goes back when it is told
    /// to or when nothing destroys the checkpoint in time
    /// </summary>
    /// <param name="device">The interface to change</param>
    /// <returns>The object path of the checkpoint</returns>
    private async Task<string> CheckpointAsync(string device)
    {
        ObjectPath[] devices = (await this.DevicesAsync())
            .Where(entry => entry.Path == device || entry.Properties["DeviceType"].GetUInt32() == WifiType)
            .Select(entry => new ObjectPath(entry.Path))
            .ToArray();
        return await bus.CallAsync(
            new BusCall(Service, ManagerPath, Service, "CheckpointCreate"),
            "aouu",
            (ref MessageWriter writer) =>
            {
                writer.WriteArray(devices);
                writer.WriteUInt32((uint)s_checkpoint.TotalSeconds);
                writer.WriteUInt32(CheckpointFlags);
            },
            static (Message reply, object? _) => reply.GetBodyReader().ReadObjectPathAsString());
    }

    /// <summary>
    /// Gives an Ethernet interface the settings of a change and starts it
    /// </summary>
    /// <param name="device">The interface</param>
    /// <param name="change">The change</param>
    /// <returns>The active connection</returns>
    private async Task<string> ActivateEthernetAsync(string device, NetworkChange change)
    {
        string current = (await bus.PropertyAsync(Service, device, DeviceInterface, "ActiveConnection")).GetObjectPathAsString();
        if (current == NoObject)
            return await this.AddAndActivateAsync(NewConnection(change), device);
        string connection = await this.ConnectionOfAsync(current);
        Dictionary<string, Dictionary<string, VariantValue>> settings = await this.SettingsAsync(connection);
        // The profile of the image that every wired interface shares stays as it is: the interface gets a profile of its own
        if (settings["connection"].TryGetValue("multi-connect", out VariantValue shared) && shared.GetInt32() == MultiConnectMultiple)
            return await this.AddAndActivateAsync(NewConnection(change), device);
        settings["ipv4"] = Ipv4(change.Static);
        await this.UpdateAsync(connection, settings);
        return await this.ActivateAsync(connection, device);
    }

    /// <summary>
    /// Gives the connection of the Wi-Fi card chosen the settings of a change, and starts it on the card, which stops it
    /// on the previous one
    /// </summary>
    /// <param name="device">The card</param>
    /// <param name="change">The change; without a password it keeps the network in use</param>
    /// <returns>The active connection</returns>
    private async Task<string> ActivateWifiAsync(string device, NetworkChange change)
    {
        Dictionary<string, Dictionary<string, VariantValue>> settings = NewConnection(change);
        if (change.Security != WifiSecurity.Open && change.Password is null)
            await this.KeepNetworkAsync(settings);
        string address = (await bus.PropertyAsync(Service, device, WirelessInterface, "PermHwAddress")).GetString();
        settings["connection"].Remove("interface-name");
        settings["connection"]["uuid"] = ChosenWifi;
        settings["connection"]["autoconnect-priority"] = 10;
        // The card goes on trying: an access point that restarts is found again
        settings["connection"]["autoconnect-retries"] = 0;
        settings[WifiGroup]["mac-address"] = VariantValue.Array(Convert.FromHexString(address.Replace(":", string.Empty, StringComparison.Ordinal)));

        IReadOnlyList<SavedConnection> saved = await this.WifiConnectionsAsync();
        if (saved.FirstOrDefault(connection => connection.Id == SpareWifi) is SavedConnection spare)
            await this.StopAsync(spare);
        if (saved.FirstOrDefault(connection => connection.Id == ChosenWifi) is not SavedConnection chosen)
            return await this.AddAndActivateAsync(settings, device);
        await this.UpdateAsync(chosen.Path, settings);
        return await this.ActivateAsync(chosen.Path, device);
    }

    /// <summary>
    /// Puts the network and the password of the Wi-Fi in use in the settings of a new connection
    /// </summary>
    /// <param name="settings">The settings</param>
    /// <returns>A task that completes when the settings have them</returns>
    /// <exception cref="InvalidOperationException">No Wi-Fi is connected to the network of the settings</exception>
    private async Task KeepNetworkAsync(Dictionary<string, Dictionary<string, VariantValue>> settings)
    {
        foreach ((_, Dictionary<string, VariantValue> device) in await this.DevicesAsync())
        {
            if (device["DeviceType"].GetUInt32() != WifiType || device["State"].GetUInt32() != DeviceActivated)
                continue;
            string connection = await this.ConnectionOfAsync(device["ActiveConnection"].GetObjectPathAsString());
            Dictionary<string, Dictionary<string, VariantValue>> saved = await this.SettingsAsync(connection, withSecrets: true);
            if (Ssid(saved[WifiGroup]["ssid"]) != Ssid(settings[WifiGroup]["ssid"]))
                continue;
            if (saved[WifiGroup].TryGetValue("hidden", out VariantValue hidden))
                settings[WifiGroup]["hidden"] = hidden;
            settings[WifiSecurityGroup] = saved[WifiSecurityGroup];
            return;
        }
        throw new InvalidOperationException("the Wi-Fi network has no saved password");
    }

    /// <summary>
    /// Saves the spare connection, the one of the card chosen without its card, and deletes the other Wi-Fi connections.
    /// The two share a static address, so from here on neither looks for another machine that has it: the card chosen
    /// takes it back from the other
    /// </summary>
    /// <returns>A task that completes when the two connections are the only ones of the Wi-Fi</returns>
    private async Task SaveSpareWifiAsync()
    {
        IReadOnlyList<SavedConnection> saved = await this.WifiConnectionsAsync();
        string chosen = saved.First(connection => connection.Id == ChosenWifi).Path;
        Dictionary<string, Dictionary<string, VariantValue>> settings = await this.SettingsAsync(chosen, withSecrets: true);
        settings["ipv4"]["dad-timeout"] = 0;
        await this.UpdateAsync(chosen, settings);
        settings["connection"]["uuid"] = SpareWifi;
        settings["connection"]["autoconnect-priority"] = -10;
        settings[WifiGroup].Remove("mac-address");
        if (saved.FirstOrDefault(connection => connection.Id == SpareWifi) is SavedConnection spare)
        {
            await this.UpdateAsync(spare.Path, settings);
        }
        else
        {
            await bus.CallAsync(new BusCall(Service, SettingsPath, SettingsInterface, "AddConnection"), "a{sa{sv}}", (ref MessageWriter writer) => WriteSettings(ref writer, settings));
        }
        foreach (SavedConnection other in saved.Where(connection => connection.Id is not (ChosenWifi or SpareWifi)))
            await this.DeleteAsync(other);
    }

    /// <summary>
    /// Stops a saved connection on the interface that runs it, if any does
    /// </summary>
    /// <param name="connection">The saved connection</param>
    /// <returns>A task that completes when no interface runs it</returns>
    private async Task StopAsync(SavedConnection connection)
    {
        foreach ((_, Dictionary<string, VariantValue> device) in await this.DevicesAsync())
        {
            string active = device["ActiveConnection"].GetObjectPathAsString();
            if (active != NoObject && await this.ConnectionOfAsync(active) == connection.Path)
                await this.CallAsync(ManagerPath, Service, "DeactivateConnection", active);
        }
    }

    /// <summary>
    /// The saved Wi-Fi connections
    /// </summary>
    /// <returns>The connections</returns>
    private async Task<IReadOnlyList<SavedConnection>> WifiConnectionsAsync()
    {
        ObjectPath[] paths = await bus.CallAsync(
            new BusCall(Service, SettingsPath, SettingsInterface, "ListConnections"),
            string.Empty,
            static (ref MessageWriter _) => { },
            static (Message reply, object? _) => reply.GetBodyReader().ReadArrayOfObjectPath());
        List<SavedConnection> connections = [];
        foreach (ObjectPath path in paths)
        {
            Dictionary<string, VariantValue> connection = (await this.SettingsAsync(path.ToString()))["connection"];
            if (connection["type"].GetString() == WifiGroup)
                connections.Add(new SavedConnection(path.ToString(), connection["uuid"].GetString()));
        }
        return connections;
    }

    /// <summary>
    /// Saves a new connection and starts it on an interface
    /// </summary>
    /// <param name="settings">The settings of the connection</param>
    /// <param name="device">The interface</param>
    /// <returns>The active connection</returns>
    private Task<string> AddAndActivateAsync(Dictionary<string, Dictionary<string, VariantValue>> settings, string device) =>
        bus.CallAsync(
            new BusCall(Service, ManagerPath, Service, "AddAndActivateConnection"),
            "a{sa{sv}}oo",
            (ref MessageWriter writer) =>
            {
                WriteSettings(ref writer, settings);
                writer.WriteObjectPath(device);
                writer.WriteObjectPath(NoObject);
            },
            static (Message reply, object? _) =>
            {
                Reader reader = reply.GetBodyReader();
                reader.ReadObjectPathAsString();
                return reader.ReadObjectPathAsString();
            });

    /// <summary>
    /// Starts a saved connection on an interface
    /// </summary>
    /// <param name="connection">The saved connection</param>
    /// <param name="device">The interface</param>
    /// <returns>The active connection</returns>
    private Task<string> ActivateAsync(string connection, string device) =>
        bus.CallAsync(
            new BusCall(Service, ManagerPath, Service, "ActivateConnection"),
            "ooo",
            (ref MessageWriter writer) =>
            {
                writer.WriteObjectPath(connection);
                writer.WriteObjectPath(device);
                writer.WriteObjectPath(NoObject);
            },
            static (Message reply, object? _) => reply.GetBodyReader().ReadObjectPathAsString());

    /// <summary>
    /// Writes the settings of a saved connection
    /// </summary>
    /// <param name="connection">The saved connection</param>
    /// <param name="settings">The settings</param>
    /// <returns>A task that completes when the settings are saved</returns>
    private Task UpdateAsync(string connection, Dictionary<string, Dictionary<string, VariantValue>> settings) =>
        bus.CallAsync(new BusCall(Service, connection, ConnectionInterface, "Update"), "a{sa{sv}}", (ref MessageWriter writer) => WriteSettings(ref writer, settings));

    /// <summary>
    /// Deletes a saved connection, which stops it where it is up
    /// </summary>
    /// <param name="connection">The saved connection</param>
    /// <returns>A task that completes when the connection is deleted</returns>
    private Task DeleteAsync(SavedConnection connection) =>
        bus.CallAsync(new BusCall(Service, connection.Path, ConnectionInterface, "Delete"), string.Empty, static (ref MessageWriter _) => { });

    /// <summary>
    /// Calls a method that takes an object path
    /// </summary>
    /// <param name="path">The object of the method</param>
    /// <param name="interfaceName">The interface of the method</param>
    /// <param name="method">The method</param>
    /// <param name="argument">The object path it takes</param>
    /// <returns>A task that completes when the method answered</returns>
    private Task CallAsync(string path, string interfaceName, string method, string argument) =>
        bus.CallAsync(new BusCall(Service, path, interfaceName, method), "o", (ref MessageWriter writer) => writer.WriteObjectPath(argument));

    /// <summary>
    /// Waits for a gateway to answer on an interface: a datagram bound to the interface makes the kernel look for it, and
    /// the ARP table tells whether it answered
    /// </summary>
    /// <param name="interfaceName">The interface</param>
    /// <param name="gateway">The gateway</param>
    /// <param name="cancellation">Cancels the wait</param>
    /// <returns>A task that completes when the gateway answered</returns>
    /// <exception cref="InvalidOperationException">The gateway did not answer in time</exception>
    private static async Task ReachAsync(string interfaceName, IPAddress gateway, CancellationToken cancellation)
    {
        const int SocketLevel = 1;
        const int BindToDevice = 25;
        const int DiscardPort = 9;
        using Socket socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        socket.SetRawSocketOption(SocketLevel, BindToDevice, Encoding.ASCII.GetBytes(interfaceName));
        long start = Environment.TickCount64;
        while (!Answered(await File.ReadAllLinesAsync("/proc/net/arp", cancellation), interfaceName, gateway))
        {
            if (Environment.TickCount64 - start > s_gateway.TotalMilliseconds)
                throw new InvalidOperationException($"the gateway {gateway} does not answer");
            try
            {
                await socket.SendToAsync(ReadOnlyMemory<byte>.Empty, new IPEndPoint(gateway, DiscardPort), cancellation);
            }
            catch (SocketException)
            {
                // A gateway that did not answer the previous datagram, or one that refuses it: the ARP table tells which
            }
            await Task.Delay(500, cancellation);
        }
    }

    /// <summary>
    /// Whether an address has an answer in the ARP table
    /// </summary>
    /// <param name="table">The lines of <c>/proc/net/arp</c>: address, hardware type, flags, hardware address, mask, interface</param>
    /// <param name="interfaceName">The interface</param>
    /// <param name="address">The address</param>
    /// <returns>Whether a machine answered for the address on the interface</returns>
    internal static bool Answered(IEnumerable<string> table, string interfaceName, IPAddress address) => table
        .Skip(1)
        .Select(line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        .Any(entry => entry[0] == address.ToString() && entry[5] == interfaceName && (Convert.ToInt32(entry[2], 16) & ArpComplete) != 0);

    /// <summary>
    /// The maker and model of a card, from the hardware database of udev
    /// </summary>
    /// <param name="device">Its path in <c>/sys</c></param>
    /// <returns>The text, or <see langword="null"/> for a card without one, as those built into a board</returns>
    private async Task<string?> ModelAsync(string device) =>
        Model(await shell.RunAsync("udevadm", ["info", "--query=property", $"--path={device}"], null, CancellationToken.None));

    /// <summary>
    /// The maker and model of a card among its udev properties: the ones of the database, or what a USB card says of itself
    /// </summary>
    /// <param name="properties">The properties, one <c>NAME=value</c> per line</param>
    /// <returns>The text, or <see langword="null"/> without a model</returns>
    internal static string? Model(string properties)
    {
        Dictionary<string, string> values = properties
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Split('=', 2))
            .Where(pair => pair.Length == 2)
            .ToDictionary(pair => pair[0], pair => pair[1]);
        string? model = values.GetValueOrDefault("ID_MODEL_FROM_DATABASE") ?? values.GetValueOrDefault("ID_MODEL")?.Replace('_', ' ');
        string? vendor = values.GetValueOrDefault("ID_VENDOR_FROM_DATABASE") ?? values.GetValueOrDefault("ID_VENDOR")?.Replace('_', ' ');
        return model is null ? null : $"{vendor} {model}".Trim();
    }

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
    /// The settings of a saved connection
    /// </summary>
    /// <param name="connection">The saved connection</param>
    /// <param name="withSecrets">Whether to add the password of a Wi-Fi connection, which the settings leave out</param>
    /// <returns>The settings, by group and name</returns>
    private async Task<Dictionary<string, Dictionary<string, VariantValue>>> SettingsAsync(string connection, bool withSecrets = false)
    {
        Dictionary<string, Dictionary<string, VariantValue>> settings = await bus.CallAsync(
            new BusCall(Service, connection, ConnectionInterface, "GetSettings"),
            string.Empty,
            static (ref MessageWriter _) => { },
            static (Message reply, object? _) => ReadSettings(reply));
        if (withSecrets && settings.TryGetValue(WifiSecurityGroup, out Dictionary<string, VariantValue>? security))
        {
            Dictionary<string, Dictionary<string, VariantValue>> secrets = await bus.CallAsync(
                new BusCall(Service, connection, ConnectionInterface, "GetSecrets"),
                "s",
                (ref MessageWriter writer) => writer.WriteString(WifiSecurityGroup),
                static (Message reply, object? _) => ReadSettings(reply));
            foreach ((string name, VariantValue value) in secrets[WifiSecurityGroup])
                security[name] = value;
        }
        return settings;
    }

    /// <summary>
    /// Reads the settings of a connection from <c>a{sa{sv}}</c>
    /// </summary>
    /// <param name="reply">The message</param>
    /// <returns>The settings, by group and name</returns>
    private static Dictionary<string, Dictionary<string, VariantValue>> ReadSettings(Message reply)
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
    }

    /// <summary>
    /// Waits for an active connection to come up
    /// </summary>
    /// <param name="active">The active connection</param>
    /// <param name="cancellation">Cancels the wait</param>
    /// <returns>A task that completes when the connection is up</returns>
    /// <exception cref="InvalidOperationException">The connection went down, or did not come up in time</exception>
    private async Task WaitActivatedAsync(string active, CancellationToken cancellation)
    {
        long start = Environment.TickCount64;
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
            if (state == ConnectionDeactivated || Environment.TickCount64 - start > s_activation.TotalMilliseconds)
                throw new InvalidOperationException("the connection did not come up");
            await Task.Delay(500, cancellation);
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
                ["type"] = change.Kind == NetworkKind.WiFi ? WifiGroup : "802-3-ethernet",
                ["interface-name"] = change.Interface,
                ["autoconnect"] = true,
            },
            ["ipv4"] = Ipv4(change.Static),
            ["ipv6"] = new Dictionary<string, VariantValue> { ["method"] = "auto" },
        };
        if (change.Kind == NetworkKind.WiFi)
        {
            settings[WifiGroup] = new Dictionary<string, VariantValue>
            {
                ["ssid"] = VariantValue.Array(Encoding.UTF8.GetBytes(change.Ssid!)),
                ["mode"] = "infrastructure",
                ["hidden"] = change.Hidden,
            };
            if (change.Security != WifiSecurity.Open)
            {
                settings[WifiSecurityGroup] = new Dictionary<string, VariantValue>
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
    /// The Wi-Fi network of an access point
    /// </summary>
    /// <param name="accessPoint">The properties of the access point</param>
    /// <returns>The network</returns>
    private static WifiNetwork NetworkOf(Dictionary<string, VariantValue> accessPoint) => new WifiNetwork(
        Ssid(accessPoint["Ssid"]),
        accessPoint["Strength"].GetByte(),
        Security(accessPoint["Flags"].GetUInt32(), accessPoint["WpaFlags"].GetUInt32(), accessPoint["RsnFlags"].GetUInt32()));

    /// <summary>
    /// The name of a Wi-Fi network from its bytes
    /// </summary>
    /// <param name="value">The <c>Ssid</c> property</param>
    /// <returns>The name</returns>
    private static string Ssid(VariantValue value) => Encoding.UTF8.GetString(value.GetArray<byte>());

    #endregion

    #region Nested types

    /// <summary>
    /// A saved connection
    /// </summary>
    /// <param name="Path">Its object path</param>
    /// <param name="Id">Its UUID</param>
    private sealed record SavedConnection(string Path, string Id);

    #endregion
}
