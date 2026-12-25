namespace LuxOs.Panel.Tests;

/// <summary>
/// The context of a page that no longer runs what is posted to it, as one whose thread is held
/// </summary>
public sealed class FrozenPage : SynchronizationContext
{
    #region Public methods

    /// <inheritdoc />
    public override void Post(SendOrPostCallback d, object? state)
    {
    }

    /// <summary>
    /// Runs an action on a thread of the page
    /// </summary>
    /// <param name="action">The action</param>
    /// <returns>Whether the action ended</returns>
    public static bool Run(Action action)
    {
        Thread thread = new Thread(() =>
        {
            SetSynchronizationContext(new FrozenPage());
            action();
        }) { IsBackground = true };
        thread.Start();
        return thread.Join(TimeSpan.FromSeconds(5));
    }

    #endregion
}
