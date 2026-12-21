using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DeskBot.Core.Storage;

/// <summary>Atomic JSON хадгалалт. Эвдэрсэн файлыг .corrupt болгож нөөцлөөд default руу буцна.</summary>
public static class JsonFileStore
{
    private const int ReadAttempts = 3;

    public static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
        PropertyNameCaseInsensitive = true,
    };

    /// <summary>Never throws for a missing, locked, unreadable or corrupt file.</summary>
    public static T LoadOrDefault<T>(string path, Func<T> fallback)
    {
        if (ReadWithRetry(path) is not { } json) return fallback();
        try
        {
            return JsonSerializer.Deserialize<T>(json, Options) ?? fallback();
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            BackUp(path);
            return fallback();
        }
    }

    public static void SaveAtomic<T>(string path, T value)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var tmp = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(tmp, JsonSerializer.Serialize(value, Options));
            if (File.Exists(path)) File.Replace(tmp, path, destinationBackupFileName: null);
            else File.Move(tmp, path);
        }
        catch
        {
            try { File.Delete(tmp); } catch { /* best effort */ }
            throw;
        }
    }

    /// <summary>Antivirus and sync tools can hold a file for a moment, so a failed read is tried again.</summary>
    private static string? ReadWithRetry(string path)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return File.Exists(path) ? File.ReadAllText(path) : null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (attempt < ReadAttempts)
                {
                    Thread.Sleep(50);
                    continue;
                }
                BackUp(path); // the next save would overwrite a file we could not read
                return null;
            }
        }
    }

    private static void BackUp(string path)
    {
        var stamp = DateTime.Now.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
        try { File.Copy(path, $"{path}.corrupt-{stamp}", overwrite: true); } catch { /* best effort */ }
    }
}
