using LuxOs.Panel.Configuration;
using LuxOs.Panel.HostSystem;
using Microsoft.Extensions.Options;

namespace LuxOs.Panel.Storage;

/// <summary>
/// The network shares mounted on the host for a moment, as for a test or a backup
/// </summary>
/// <param name="shell">The programs of the host</param>
/// <param name="options">The settings of the panel</param>
public sealed class HostShares(HostShell shell, IOptions<PanelOptions> options)
{
    #region Static fields

    /// <summary>
    /// The SMB dialects tried, the newest first
    /// </summary>
    private static readonly string[] s_smbVersions = ["3.1.1", "3.0", "2.1", "2.0"];

    #endregion

    #region Public methods

    /// <summary>
    /// Mounts a share with the newest SMB dialect it answers, or with NFS
    /// </summary>
    /// <param name="share">The share</param>
    /// <param name="where">The folder it is mounted in</param>
    /// <param name="writable">Whether the mount is read and write</param>
    /// <param name="name">The name of the file that holds the credentials while the mount reads them</param>
    /// <param name="limit">How long each dialect may take</param>
    /// <param name="cancellation">Cancels the mount</param>
    /// <returns>The SMB dialect the server answered, none for NFS</returns>
    /// <exception cref="HostCommandException">The share refused the mount</exception>
    /// <exception cref="TimeoutException">The share did not answer in time</exception>
    public async Task<string?> MountAsync(
        NetworkShare share, string where, bool writable, string name, TimeSpan limit, CancellationToken cancellation)
    {
        string? credentials = null;
        if (share.Credentials is not null)
        {
            credentials = options.Value.CredentialsFile(name);
            await shell.WriteFileAsync(credentials, share.Credentials.FileText(), "0600", cancellation);
        }
        try
        {
            Exception? failure = null;
            foreach (string? version in share.Protocol == ShareProtocol.Smb ? s_smbVersions : new string?[] { null })
            {
                MusicMount mount = MusicMount.ForShare(share, version, credentials, where, writable);
                using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
                timeout.CancelAfter(limit);
                try
                {
                    string mountOptions = string.Join(',', mount.Options.Where(option => option != MusicMount.NetworkOption));
                    await shell.RunAsync("mount", ["-t", mount.Type, "-o", mountOptions, mount.What, where], null, timeout.Token);
                    return version;
                }
                catch (HostCommandException refused)
                {
                    // An older dialect the server does not speak says nothing of why a newer one was refused
                    if (failure is null || !refused.Error.Contains("error(95)", StringComparison.Ordinal))
                        failure = refused;
                }
                catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
                {
                    failure = new TimeoutException("timeout");
                }
            }
            throw failure!;
        }
        finally
        {
            if (credentials is not null)
                await shell.RunAsync("rm", ["-f", credentials], null, CancellationToken.None);
        }
    }

    #endregion
}
