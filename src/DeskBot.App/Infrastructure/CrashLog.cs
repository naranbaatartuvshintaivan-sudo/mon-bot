using System;
using System.IO;
using System.Text;
using DeskBot.Core.Diagnostics;

namespace DeskBot.App.Infrastructure;

internal static class AppPaths
{
    public static string DataDir { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DeskBot");

    public static string LogDir { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeskBot", "logs");

    public static string Settings => Path.Combine(DataDir, "settings.json");
    public static string Reminders => Path.Combine(DataDir, "reminders.json");
}

/// <summary>One text file per day in %LocalAppData%. Never pass keys, prompts, titles, clipboard text or file names.</summary>
internal static class CrashLog
{
    private static readonly object Gate = new();
    private static bool _pruned;

    public static void Write(string message, Exception? ex = null)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(AppPaths.LogDir);
                Prune();
                var file = new FileInfo(Path.Combine(AppPaths.LogDir, $"deskbot-{DateTime.Now:yyyyMMdd}.log"));
                var entry = LogRules.Redact($"[{DateTime.Now:HH:mm:ss.fff}] {message}{(ex is null ? "" : Environment.NewLine + ex)}{Environment.NewLine}");
                if (LogRules.HasRoom(file.Exists ? file.Length : 0, Encoding.UTF8.GetByteCount(entry)))
                    File.AppendAllText(file.FullName, entry);
            }
        }
        catch { /* logging must never take the app down */ }
    }

    private static void Prune()
    {
        if (_pruned) return;
        _pruned = true;
        var names = Array.ConvertAll(Directory.GetFiles(AppPaths.LogDir), f => Path.GetFileName(f));
        foreach (var old in LogRules.Expired(names)) File.Delete(Path.Combine(AppPaths.LogDir, old));
    }
}
