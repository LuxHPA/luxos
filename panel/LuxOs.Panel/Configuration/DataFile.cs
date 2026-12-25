using System.Text.Json;
using System.Text.Json.Serialization;

namespace LuxOs.Panel.Configuration;

/// <summary>
/// The files the panel keeps in the data of the appliance. A file is written whole under a temporary name, reaches the
/// disk and then takes its name, so a power cut or a full disk leaves the one before it
/// </summary>
public static class DataFile
{
    #region Static fields

    /// <summary>
    /// The format of the JSON files
    /// </summary>
    private static readonly JsonSerializerOptions s_json = new JsonSerializerOptions(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    #endregion

    #region Public methods

    /// <summary>
    /// Reads a JSON file
    /// </summary>
    /// <typeparam name="TContent">What it holds</typeparam>
    /// <param name="path">The file</param>
    /// <param name="initial">The content without a file, or with one that cannot be read as JSON</param>
    /// <returns>The content</returns>
    public static TContent Read<TContent>(string path, TContent initial)
    {
        if (!File.Exists(path))
            return initial;
        try
        {
            return JsonSerializer.Deserialize<TContent>(File.ReadAllText(path), s_json) ?? initial;
        }
        catch (JsonException)
        {
            return initial;
        }
    }

    /// <summary>
    /// Writes a JSON file
    /// </summary>
    /// <typeparam name="TContent">What it holds</typeparam>
    /// <param name="path">The file</param>
    /// <param name="content">The content</param>
    /// <param name="secret">Whether only root can read it</param>
    public static void Write<TContent>(string path, TContent content, bool secret = false) =>
        WriteText(path, JsonSerializer.Serialize(content, s_json), secret);

    /// <summary>
    /// Writes a text file
    /// </summary>
    /// <param name="path">The file</param>
    /// <param name="text">The text</param>
    /// <param name="secret">Whether only root can read it</param>
    public static void WriteText(string path, string text, bool secret = false)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + ".new";
        // One left by a writing cut short would keep its mode
        File.Delete(temporary);
        FileStreamOptions options = new FileStreamOptions { Mode = FileMode.Create, Access = FileAccess.Write };
        if (secret && !OperatingSystem.IsWindows())
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        using (FileStream file = new FileStream(temporary, options))
        {
            using (StreamWriter writer = new StreamWriter(file, leaveOpen: true))
                writer.Write(text);
            file.Flush(true);
        }
        File.Move(temporary, path, true);
    }

    #endregion
}
