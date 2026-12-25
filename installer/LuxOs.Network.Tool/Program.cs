// Lux OS network file
//
// Writes the network of a network file into a folder as NetworkManager connections, for the Raspberry Pi, which reads
// the file on its card at every start. A wrong line is reported by its number: its text may hold the Wi-Fi password.
// Usage: luxos-network <network file> <folder>

using LuxOs.Network;

[assembly: System.Runtime.Versioning.SupportedOSPlatform("linux")]

try
{
    await NetworkFile.Read(args[0]).WriteAsync(args[1], CancellationToken.None);
    return 0;
}
catch (NetworkFileException error)
{
    await Console.Error.WriteLineAsync($"line {error.Line} of the network file is wrong");
    return 1;
}
