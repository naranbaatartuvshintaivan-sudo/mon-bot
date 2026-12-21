using System.Globalization;

namespace DeskBot.Core.Media;

/// <summary>One media session, sampled at a moment. Port of NowPlaying (MediaLogic.swift).</summary>
/// <param name="Source">The app that owns the session (its AppUserModelID).</param>
/// <param name="Position">Seconds at the moment of the sample.</param>
public sealed record NowPlaying(string Source, string Title, string Artist, string Album,
    double? Position, double? Duration, bool IsPlaying)
{
    /// <summary>Changes when the track changes, so the artwork must be loaded again.</summary>
    public string TrackKey => $"{Source}|{Title}|{Artist}|{Album}";

    public string Summary => Artist.Length == 0 ? Title : $"{Title} · {Artist}";

    public double? PositionAfter(double elapsed)
    {
        if (Position is not { } p) return null;
        var v = IsPlaying ? p + Math.Max(0, elapsed) : p;
        return Duration is > 0 and { } d ? Math.Min(v, d) : v;
    }

    /// <summary>0 to 1.</summary>
    public double? ProgressAfter(double elapsed) =>
        Duration is > 0 and { } d && PositionAfter(elapsed) is { } p ? Math.Clamp(p / d, 0, 1) : null;
}

public enum MediaState
{
    /// <summary>No app publishes a media session.</summary>
    NoPlayer,
    /// <summary>A session exists, but it has no track.</summary>
    NothingPlaying,
    Playing,
    Paused,
}

public readonly record struct MediaStatus(MediaState State, NowPlaying? Track)
{
    public bool WantsMusicExpression => State == MediaState.Playing;
}

public static class MediaPolicy
{
    /// <summary>
    /// Picks one session: playing first, then the one that was active last, then the order given
    /// (pass the system's current session first). A session without a title has no track.
    /// </summary>
    public static MediaStatus Resolve(IReadOnlyList<NowPlaying> sessions, string? lastActive)
    {
        if (sessions.Count == 0) return new(MediaState.NoPlayer, null);
        var tracks = sessions.Where(s => !string.IsNullOrWhiteSpace(s.Title))
            .OrderBy(s => s.Source == lastActive ? 0 : 1).ToArray(); // stable sort
        if (Array.Find(tracks, t => t.IsPlaying) is { } playing) return new(MediaState.Playing, playing);
        return tracks.Length > 0 ? new(MediaState.Paused, tracks[0]) : new(MediaState.NothingPlaying, null);
    }

    /// <summary>m:ss or h:mm:ss.</summary>
    public static string Clock(double seconds)
    {
        var s = (long)Math.Max(0, Math.Floor(seconds));
        return s >= 3600
            ? string.Create(CultureInfo.InvariantCulture, $"{s / 3600}:{s / 60 % 60:00}:{s % 60:00}")
            : string.Create(CultureInfo.InvariantCulture, $"{s / 60}:{s % 60:00}");
    }
}
