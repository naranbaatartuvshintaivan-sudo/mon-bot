using System.Text.RegularExpressions;

namespace DeskBot.Core.Diagnostics;

/// <summary>Retention, size cap and redaction for the daily log files. File access stays in the app.</summary>
public static partial class LogRules
{
    public const int KeepFiles = 7;
    public const long MaxFileBytes = 5 * 1024 * 1024;

    /// <summary>Log files to delete: everything but the newest <see cref="KeepFiles"/>. Other files are left alone.</summary>
    public static IReadOnlyList<string> Expired(IEnumerable<string> fileNames) =>
        fileNames.Where(n => LogName().IsMatch(n)).OrderDescending(StringComparer.Ordinal).Skip(KeepFiles).ToList();

    public static bool HasRoom(long currentBytes, long entryBytes) => currentBytes + entryBytes <= MaxFileBytes;

    /// <summary>Replaces absolute paths, because exception messages can hold the user's name and file names, and Google API keys.</summary>
    public static string Redact(string text) => ApiKey().Replace(AbsolutePath().Replace(text, "<path>"), "<key>");

    [GeneratedRegex(@"^deskbot-\d{8}\.log$")]
    private static partial Regex LogName();

    [GeneratedRegex(@"\b(?:AIza|AQ\.)[\w\-]{20,}")]
    private static partial Regex ApiKey();

    // An unquoted path can contain spaces, so it runs to the next character a path cannot hold.
    [GeneratedRegex(@"(?:\b[A-Za-z]:\\|\\\\)[^:*?""'<>|\r\n]*")]
    private static partial Regex AbsolutePath();
}
