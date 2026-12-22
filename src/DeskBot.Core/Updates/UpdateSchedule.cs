namespace DeskBot.Core.Updates;

/// <summary>When the app may look for a new version by itself.</summary>
public static class UpdateSchedule
{
    /// <summary>At most one silent check per day.</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromDays(1);

    /// <param name="last">The last check that got an answer. Null before the first one.</param>
    public static bool IsDue(bool enabled, DateTimeOffset? last, DateTimeOffset now) =>
        enabled && (last is not { } t || t > now || now - t >= Interval); // t > now: the clock was set back
}
