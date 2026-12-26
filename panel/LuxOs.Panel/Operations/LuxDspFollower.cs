namespace LuxOs.Panel.Operations;

/// <summary>
/// Keeps LuxController on the address of the LuxDSP of the appliance, which changes when the network gives the appliance
/// another one: a page of LuxController opens LuxDSP at that address from any computer of the home network
/// </summary>
/// <param name="operations">The operations on the services</param>
/// <param name="log">The log of the panel</param>
public sealed class LuxDspFollower(ServiceOperations operations, ILogger<LuxDspFollower> log) : BackgroundService
{
    #region Protected methods

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
            try
            {
                await operations.FollowLuxDspAsync();
            }
            catch (Exception error)
            {
                log.LogWarning(error, "LuxController did not get the address of LuxDSP");
            }
        }
    }

    #endregion
}
