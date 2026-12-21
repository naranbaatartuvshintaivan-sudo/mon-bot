namespace DeskBot.Core.Activity;

/// <summary>
/// Copy → ✓. Port of ClipboardPolicy (ActivityLogic.swift). Looks only at the names of the clipboard formats, never at the data.
/// </summary>
public static class ClipboardPolicy
{
    /// <summary>How long the ✓ stays.</summary>
    public static readonly TimeSpan CheckDuration = TimeSpan.FromSeconds(1.2);
    /// <summary>Shortest time between two reactions.</summary>
    public static readonly TimeSpan Throttle = TimeSpan.FromSeconds(0.8);

    /// <summary>
    /// Password managers add these. Two of them carry a yes/no value; reading it would mean opening the data,
    /// so their presence alone is enough to stay quiet.
    /// </summary>
    public static readonly IReadOnlySet<string> QuietFormats = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "ExcludeClipboardContentFromMonitorProcessing",
        "CanIncludeInClipboardHistory",
        "CanUploadToCloudClipboard",
        "Clipboard Viewer Ignore",
    };

    public static bool ShouldReact(IReadOnlyCollection<string> formats) =>
        formats.Count > 0 && !formats.Any(QuietFormats.Contains);
}

/// <summary>Drops reactions that come too close together.</summary>
public sealed class ReactionThrottle(TimeSpan minInterval)
{
    private DateTimeOffset? _last;

    public bool Allow(DateTimeOffset now)
    {
        if (_last is { } last && now - last < minInterval) return false;
        _last = now;
        return true;
    }
}

public static class DownloadFiles
{
    /// <summary>Chrome and Edge, Safari, Firefox, others, Opera.</summary>
    public static readonly IReadOnlySet<string> PartialExtensions =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".crdownload", ".download", ".part", ".partial", ".opdownload" };

    public static bool IsInProgress(string fileName) =>
        !fileName.StartsWith('.') && PartialExtensions.Contains(Path.GetExtension(fileName));

    public static bool AnyInProgress(IEnumerable<string> fileNames) => fileNames.Any(IsInProgress);
}

/// <summary>Apps that are starting. An entry is dropped after <see cref="Timeout"/> if its end is never reported.</summary>
public sealed class PendingLaunches
{
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(8);

    private readonly Dictionary<int, DateTimeOffset> _started = [];

    public bool IsEmpty => _started.Count == 0;

    public void Begin(int processId, DateTimeOffset now) => _started[processId] = now;
    public void End(int processId) => _started.Remove(processId);

    /// <returns>True when nothing is pending any more.</returns>
    public bool Prune(DateTimeOffset now)
    {
        foreach (var id in _started.Where(p => now - p.Value >= Timeout).Select(p => p.Key).ToArray())
            _started.Remove(id);
        return IsEmpty;
    }
}
