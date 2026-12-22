namespace LuxOs.Installer.SystemImage;

/// <summary>
/// The system the stick installs: what goes into a system slot and the GRUB configuration of the boot partition
/// </summary>
public interface ISystemImage
{
    /// <summary>
    /// Checks that the system is whole on the stick and fits a slot
    /// </summary>
    /// <param name="slotBytes">The size of a slot</param>
    /// <exception cref="InvalidOperationException">The system is missing or does not fit</exception>
    void Check(long slotBytes);

    /// <summary>
    /// Writes the system into a slot
    /// </summary>
    /// <param name="slot">The device of the slot</param>
    /// <param name="progress">The share written, 0 to 1</param>
    /// <param name="cancellationToken">Stops the writing</param>
    /// <returns>A task that completes when the system is on the disk</returns>
    Task WriteAsync(string slot, IProgress<double> progress, CancellationToken cancellationToken);

    /// <summary>
    /// Reads the slot back from the disk and compares it with the system
    /// </summary>
    /// <param name="slot">The device of the slot</param>
    /// <param name="progress">The share verified, 0 to 1</param>
    /// <param name="cancellationToken">Stops the verification</param>
    /// <returns>A task that completes when the slot is verified</returns>
    /// <exception cref="InvalidOperationException">The slot differs from the system</exception>
    Task VerifyAsync(string slot, IProgress<double> progress, CancellationToken cancellationToken);

    /// <summary>
    /// The GRUB configuration of the boot partition
    /// </summary>
    string GrubConfig { get; }
}
