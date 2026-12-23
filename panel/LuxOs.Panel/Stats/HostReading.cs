namespace LuxOs.Panel.Stats;

/// <summary>
/// A reading of the host; a value the host does not give is <see langword="null"/>
/// </summary>
/// <param name="CpuPercent">The use of all the processors since the previous reading, 0 to 100</param>
/// <param name="TemperatureCelsius">The temperature of the processor</param>
/// <param name="Memory">The memory</param>
/// <param name="Data">The space of the disk of the data</param>
public sealed record HostReading(double? CpuPercent, double? TemperatureCelsius, MemoryReading? Memory, DiskReading? Data);

/// <summary>
/// The memory of the host
/// </summary>
/// <param name="UsedBytes">The memory in use, what the system can reclaim excluded</param>
/// <param name="TotalBytes">The memory of the host</param>
public sealed record MemoryReading(long UsedBytes, long TotalBytes);

/// <summary>
/// The space of a disk
/// </summary>
/// <param name="UsedBytes">The space in use</param>
/// <param name="TotalBytes">The size of the disk</param>
public sealed record DiskReading(long UsedBytes, long TotalBytes);

/// <summary>
/// The resources a service uses; a value not measured is <see langword="null"/>
/// </summary>
/// <param name="CpuPercent">The share of all the processors since the previous reading, 0 to 100</param>
/// <param name="MemoryBytes">The memory it holds</param>
public sealed record ServiceUsage(double? CpuPercent, long? MemoryBytes);
