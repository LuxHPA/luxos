using System.Diagnostics;
using Docker.DotNet.Models;
using LuxOs.Panel.Catalog;
using LuxOs.Panel.Configuration;
using LuxOs.Panel.Containers;
using LuxOs.Panel.Operations;
using LuxOs.Panel.Player;
using Microsoft.Extensions.Options;

namespace LuxOs.Panel.Stats;

/// <summary>
/// The statistics in real time, without history: while a page watches them, every few seconds the state of the
/// services, the host and the use of each running service are read again; with no page watching, nothing is read
/// </summary>
public sealed class StatsMonitor
{
    #region Fields

    /// <summary>
    /// The readings of the host
    /// </summary>
    private readonly IHostMetrics _host;

    /// <summary>
    /// The Docker Engine of the host, on an appliance with services in containers
    /// </summary>
    private readonly DockerHost? _docker;

    /// <summary>
    /// The state of the services
    /// </summary>
    private readonly ServiceBoard _board;

    /// <summary>
    /// The service manager of the host
    /// </summary>
    private readonly IUnitManager _units;

    /// <summary>
    /// The settings of the panel
    /// </summary>
    private readonly PanelOptions _options;

    /// <summary>
    /// The log of the panel
    /// </summary>
    private readonly ILogger<StatsMonitor> _logger;

    /// <summary>
    /// Guards the watchers and the loop
    /// </summary>
    private readonly Lock _lock = new Lock();

    /// <summary>
    /// The processor time of each service at the previous reading, with the clock it is measured against
    /// </summary>
    private readonly Dictionary<ServiceId, (TimeSpan Used, TimeSpan Clock)> _previous = [];

    /// <summary>
    /// The pages watching
    /// </summary>
    private int _watchers;

    /// <summary>
    /// The loop of the readings, while a page watches
    /// </summary>
    private Task? _loop;

    #endregion

    #region Constructor

    /// <summary>
    /// Creates the monitor
    /// </summary>
    /// <param name="host">The readings of the host</param>
    /// <param name="board">The state of the services</param>
    /// <param name="units">The service manager of the host</param>
    /// <param name="options">The settings of the panel</param>
    /// <param name="logger">The log of the panel</param>
    /// <param name="docker">The Docker Engine of the host, on an appliance with services in containers</param>
    public StatsMonitor(IHostMetrics host, ServiceBoard board, IUnitManager units, IOptions<PanelOptions> options, ILogger<StatsMonitor> logger, DockerHost? docker = null)
    {
        this._host = host;
        this._docker = docker;
        this._board = board;
        this._units = units;
        this._options = options.Value;
        this._logger = logger;
    }

    #endregion

    #region Public methods

    /// <summary>
    /// Starts watching: the readings go on until every watch is disposed
    /// </summary>
    /// <returns>The watch</returns>
    public IDisposable Watch()
    {
        lock (this._lock)
        {
            this._watchers++;
            if (this._loop is null || this._loop.IsCompleted)
                this._loop = Task.Run(this.RunAsync);
        }
        return new Watching(this);
    }

    #endregion

    #region Private methods

    /// <summary>
    /// Reads every few seconds while a page watches
    /// </summary>
    /// <returns>A task that completes when no page watches</returns>
    private async Task RunAsync()
    {
        TimeSpan interval = TimeSpan.FromSeconds(this._options.StatsIntervalSeconds);
        while (true)
        {
            lock (this._lock)
            {
                if (this._watchers == 0)
                {
                    this._loop = null;
                    return;
                }
            }

            try
            {
                await this._board.RefreshAsync(CancellationToken.None);
                this.Host = this._host.Read();
                this.Services = await this.ReadServicesAsync();
                this.Updated?.Invoke();
            }
            catch (Exception error)
            {
                this._logger.LogWarning(error, "the statistics could not be read");
            }
            await Task.Delay(interval);
        }
    }

    /// <summary>
    /// The use of each running service since the previous reading
    /// </summary>
    /// <returns>The use, by service</returns>
    private async Task<IReadOnlyDictionary<ServiceId, ServiceUsage>> ReadServicesAsync()
    {
        Dictionary<ServiceId, ServiceUsage> usages = [];
        foreach (Operations.ServiceStatus status in this._board.Statuses.Where(status => status.State == ServiceState.Running))
        {
            ServiceId id = status.Entry.Id;
            if (id == ServiceId.Panel)
            {
                using Process self = Process.GetCurrentProcess();
                usages[id] = new ServiceUsage(this.Share(id, self.TotalProcessorTime, Stopwatch.GetElapsedTime(0), Environment.ProcessorCount), self.WorkingSet64);
            }
            else if (id == ServiceId.LuxPlayer)
            {
                if (await this._units.UsageAsync(this._options.LuxPlayerUnit) is UnitUsage unit)
                    usages[id] = new ServiceUsage(this.Share(id, unit.CpuTime, Stopwatch.GetElapsedTime(0), Environment.ProcessorCount), unit.MemoryBytes);
            }
            else if (status.ContainerId is string container && this._docker is DockerHost docker)
            {
                ContainerStatsResponse stats = await docker.StatsAsync(container, CancellationToken.None);
                // A container that is starting or stopping has no counters yet; Docker counts the processors of the host
                // in nanoseconds, all of them together
                if (stats.CPUStats is { CPUUsage: { } cpu, SystemUsage: ulong system } && stats.MemoryStats is { Usage: ulong memory } memoryStats)
                {
                    usages[id] = new ServiceUsage(
                        this.Share(id, TimeSpan.FromMicroseconds(cpu.TotalUsage / 1000.0), TimeSpan.FromMicroseconds(system / 1000.0), 1),
                        (long)(memory - InactiveFile(memoryStats)));
                }
            }
        }
        return usages;
    }

    /// <summary>
    /// The share of all the processors a service used since the previous reading
    /// </summary>
    /// <param name="id">The service</param>
    /// <param name="used">The processor time it used so far</param>
    /// <param name="clock">The clock the time is measured against</param>
    /// <param name="processors">The processors the clock runs for: the clock of Docker already counts them all</param>
    /// <returns>The share, 0 to 100, or <see langword="null"/> on the first reading</returns>
    private double? Share(ServiceId id, TimeSpan used, TimeSpan clock, int processors)
    {
        bool known = this._previous.TryGetValue(id, out (TimeSpan Used, TimeSpan Clock) previous);
        this._previous[id] = (used, clock);
        if (!known || clock <= previous.Clock || used < previous.Used)
            return null;

        return 100 * (used - previous.Used) / ((clock - previous.Clock) * processors);
    }

    /// <summary>
    /// The memory of a container the system reclaims first, which the memory it holds leaves out, as Docker shows it
    /// </summary>
    /// <param name="memory">The memory of the container</param>
    /// <returns>The inactive file cache, under cgroup v2 or v1</returns>
    private static ulong InactiveFile(MemoryStats memory) =>
        memory.Stats is null ? 0
        : memory.Stats.TryGetValue("inactive_file", out ulong v2) ? v2
        : memory.Stats.TryGetValue("total_inactive_file", out ulong v1) ? v1
        : 0;

    #endregion

    #region Properties

    /// <summary>
    /// The host at the last reading
    /// </summary>
    public HostReading? Host { get; private set; }

    /// <summary>
    /// The use of each running service at the last reading
    /// </summary>
    public IReadOnlyDictionary<ServiceId, ServiceUsage> Services { get; private set; } = new Dictionary<ServiceId, ServiceUsage>();

    #endregion

    #region Events

    /// <summary>
    /// Raised after each reading
    /// </summary>
    public event Action? Updated;

    #endregion

    #region Nested types

    /// <summary>
    /// A watch of a page
    /// </summary>
    /// <param name="monitor">The monitor watched</param>
    private sealed class Watching(StatsMonitor monitor) : IDisposable
    {
        /// <summary>
        /// Whether the watch ended
        /// </summary>
        private bool _disposed;

        /// <inheritdoc />
        public void Dispose()
        {
            lock (monitor._lock)
            {
                if (this._disposed)
                    return;

                this._disposed = true;
                monitor._watchers--;
            }
        }
    }

    #endregion
}
