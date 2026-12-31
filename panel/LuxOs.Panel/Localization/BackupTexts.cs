using LuxOs.Panel.Backup;
using LuxHPA.Design.Web.Components;
using Microsoft.Extensions.Localization;

namespace LuxOs.Panel.Localization;

/// <summary>
/// The outcome of the backups as the pages tell it, with the tone of its tag
/// </summary>
public static class BackupTexts
{
    #region Public methods

    /// <summary>
    /// The outcome of the last backup, or the one running
    /// </summary>
    /// <param name="texts">The texts of the interface</param>
    /// <param name="service">The backups</param>
    /// <returns>The text</returns>
    public static string Outcome(this IStringLocalizer<Strings> texts, BackupService service) => texts["backup.outcomes." + Key(service)];

    /// <summary>
    /// The tone of the outcome of the last backup
    /// </summary>
    /// <param name="service">The backups</param>
    /// <returns>The tone</returns>
    public static LuxTone OutcomeTone(BackupService service) => Key(service) switch
    {
        "running" => LuxTone.Accent,
        "succeeded" => LuxTone.Good,
        "failed" => LuxTone.Error,
        _ => LuxTone.Neutral,
    };

    /// <summary>
    /// Why a destination does not take or give backups
    /// </summary>
    /// <param name="texts">The texts of the interface</param>
    /// <param name="error">The error</param>
    /// <returns>The text</returns>
    public static string DestinationError(this IStringLocalizer<Strings> texts, Exception error) =>
        error is DestinationNotWritableException ? texts["backup.notWritable"] : texts.ShareError(error.Message);

    #endregion

    #region Private methods

    /// <summary>
    /// The key of the outcome among the texts
    /// </summary>
    /// <param name="service">The backups</param>
    /// <returns>The key</returns>
    private static string Key(BackupService service) => service.Running ? "running"
        : service.Settings.LastRun is null ? "never"
        : service.Settings.LastError is null ? "succeeded" : "failed";

    #endregion
}
