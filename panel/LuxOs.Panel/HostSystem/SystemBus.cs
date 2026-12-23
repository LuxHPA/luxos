using Tmds.DBus.Protocol;

namespace LuxOs.Panel.HostSystem;

/// <summary>
/// The system bus of the host, reached on the socket the panel shares with it: method calls and properties of the
/// services of the host, as NetworkManager and the services of systemd
/// </summary>
public sealed class SystemBus
{
    #region Constants

    /// <summary>
    /// The interface of the properties of an object
    /// </summary>
    private const string PropertiesInterface = "org.freedesktop.DBus.Properties";

    #endregion

    #region Public methods

    /// <summary>
    /// Calls a method that answers nothing the panel reads
    /// </summary>
    /// <param name="call">The method and its target</param>
    /// <param name="signature">The signature of its arguments, empty for none</param>
    /// <param name="write">Writes the arguments</param>
    /// <returns>A task that completes when the method answered</returns>
    public Task CallAsync(BusCall call, string signature, ArgumentWriter write) =>
        this.CallAsync(call, signature, write, static (Message _, object? _) => true);

    /// <summary>
    /// Calls a method and reads its answer
    /// </summary>
    /// <typeparam name="T">The type of the answer</typeparam>
    /// <param name="call">The method and its target</param>
    /// <param name="signature">The signature of its arguments, empty for none</param>
    /// <param name="write">Writes the arguments</param>
    /// <param name="read">Reads the answer</param>
    /// <returns>The answer</returns>
    public Task<T> CallAsync<T>(BusCall call, string signature, ArgumentWriter write, MessageValueReader<T> read)
    {
        DBusConnection connection = DBusConnection.System;
        MessageBuffer message;
        MessageWriter writer = connection.GetMessageWriter();
        try
        {
            writer.WriteMethodCallHeader(call.Destination, call.Path, call.Interface, call.Method, signature.Length == 0 ? null : signature);
            write(ref writer);
            message = writer.CreateMessage();
        }
        finally
        {
            writer.Dispose();
        }
        return connection.CallMethodAsync(message, read);
    }

    /// <summary>
    /// All the properties of an interface of an object
    /// </summary>
    /// <param name="destination">The service</param>
    /// <param name="path">The object</param>
    /// <param name="interfaceName">The interface</param>
    /// <returns>The properties, by name</returns>
    public Task<Dictionary<string, VariantValue>> PropertiesAsync(string destination, string path, string interfaceName) =>
        this.CallAsync(
            new BusCall(destination, path, PropertiesInterface, "GetAll"),
            "s",
            (ref MessageWriter writer) => writer.WriteString(interfaceName),
            static (Message reply, object? _) => reply.GetBodyReader().ReadDictionaryOfStringToVariantValue());

    /// <summary>
    /// A property of an interface of an object
    /// </summary>
    /// <param name="destination">The service</param>
    /// <param name="path">The object</param>
    /// <param name="interfaceName">The interface</param>
    /// <param name="property">The property</param>
    /// <returns>The value</returns>
    public Task<VariantValue> PropertyAsync(string destination, string path, string interfaceName, string property) =>
        this.CallAsync(
            new BusCall(destination, path, PropertiesInterface, "Get"),
            "ss",
            (ref MessageWriter writer) =>
            {
                writer.WriteString(interfaceName);
                writer.WriteString(property);
            },
            static (Message reply, object? _) => reply.GetBodyReader().ReadVariantValue());

    #endregion
}

/// <summary>
/// Writes the arguments of a method call; the writer is a struct whose position moves as it writes, so it goes by
/// reference, or the message would end with an empty body
/// </summary>
/// <param name="writer">The writer of the message</param>
public delegate void ArgumentWriter(ref MessageWriter writer);

/// <summary>
/// A method of a service of the bus
/// </summary>
/// <param name="Destination">The service, as <c>org.freedesktop.NetworkManager</c></param>
/// <param name="Path">The object</param>
/// <param name="Interface">The interface of the method</param>
/// <param name="Method">The method</param>
public sealed record BusCall(string Destination, string Path, string Interface, string Method);
