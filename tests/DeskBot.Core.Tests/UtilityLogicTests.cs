using DeskBot.Core.Activity;
using DeskBot.Core.Companion;
using DeskBot.Core.Expressions;
using DeskBot.Core.Geometry;
using DeskBot.Core.Media;
using DeskBot.Core.Monitoring;
using DeskBot.Core.Reminders;

namespace DeskBot.Core.Tests;

// Port of ActivityLogicTests.swift, MediaLogicTests.swift and the rest of ControlCenterLogicTests.swift.

public class ActivityLogicTests
{
    private static readonly DateTimeOffset T0 = DateTimeOffset.UnixEpoch;

    [Fact]
    public void Clipboard_skips_password_managers()
    {
        Assert.True(ClipboardPolicy.ShouldReact(["CF_UNICODETEXT", "HTML Format"]));
        Assert.False(ClipboardPolicy.ShouldReact(["CF_UNICODETEXT", "ExcludeClipboardContentFromMonitorProcessing"]));
        Assert.False(ClipboardPolicy.ShouldReact(["CF_UNICODETEXT", "Clipboard Viewer Ignore"]));
        Assert.False(ClipboardPolicy.ShouldReact([])); // cleared
    }

    [Fact]
    public void Throttle()
    {
        var t = new ReactionThrottle(TimeSpan.FromSeconds(1));
        Assert.True(t.Allow(T0));
        Assert.False(t.Allow(T0.AddSeconds(0.5)));
        Assert.True(t.Allow(T0.AddSeconds(1.1)));
    }

    [Theory]
    [InlineData("Unconfirmed 812.crdownload", true)]
    [InlineData("Xcode.xip.download", true)]
    [InlineData("movie.mp4.PART", true)]
    [InlineData("report.pdf", false)]
    [InlineData(".hidden.part", false)]
    [InlineData("noextension", false)]
    public void Download_extensions(string name, bool inProgress)
    {
        Assert.Equal(inProgress, DownloadFiles.IsInProgress(name));
        Assert.Equal(inProgress, DownloadFiles.AnyInProgress(["a.zip", name]));
    }

    [Fact]
    public void Pending_launches()
    {
        var p = new PendingLaunches();
        p.Begin(1, T0);
        p.Begin(2, T0.AddSeconds(5));
        p.End(1);
        Assert.False(p.IsEmpty);
        Assert.False(p.Prune(T0.AddSeconds(10)));
        Assert.True(p.Prune(T0.AddSeconds(13.5)));
    }

    [Fact]
    public void Copied_expression()
    {
        Assert.False(ExpressionRules.CanBeBaseMood(Expression.Copied));
        Assert.Equal(FaceOverlay.Check, FaceLibrary.For(Expression.Copied).Overlay);
        Assert.InRange((int)ExpressionSource.UserAction, (int)ExpressionSource.ActiveTask + 1, (int)ExpressionSource.UserClick - 1);
    }
}

public class CompanionReactionsTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 18, 9, 0, 0, TimeSpan.Zero);
    private readonly ExpressionStateMachine _machine = new();
    private readonly CompanionReactions _c;

    public CompanionReactionsTests() => _c = new CompanionReactions(_machine);

    private Expression At(double s, bool cursorNear = false)
    {
        _c.Tick(cursorNear, T0.AddSeconds(s));
        return _machine.Current;
    }

    [Fact]
    public void Quick_launch_shows_loading_for_at_least_0_8s()
    {
        _c.Busy(true, T0);
        _c.Busy(false, T0.AddSeconds(0.1));
        Assert.Equal(Expression.Processing, At(0.7));
        Assert.Equal(Expression.Idle, At(0.9));

        _c.Busy(true, T0.AddSeconds(2));
        _c.Busy(false, T0.AddSeconds(5));
        Assert.Equal(Expression.Idle, At(5));
    }

    [Fact]
    public void Cursor_near_is_happy_and_holds_1_5s()
    {
        Assert.Equal(Expression.Happy, At(0, cursorNear: true));
        Assert.Equal(Expression.Happy, At(1.4));
        Assert.Equal(Expression.Idle, At(1.6));
    }

    [Fact]
    public void Copied_shows_over_music_then_returns()
    {
        _c.Music(true, T0);
        _c.Copied(T0);
        Assert.Equal(Expression.Copied, At(1.1));
        Assert.Equal(Expression.Music, At(1.3));
        _c.Music(false, T0.AddSeconds(2));
        Assert.Equal(Expression.Idle, At(2));
    }

    [Fact]
    public void Sleeps_after_five_minutes_only_when_enabled()
    {
        _c.Idle(TimeSpan.FromMinutes(5.1), sleepEnabled: false, T0);
        Assert.Equal(Expression.Idle, At(0));
        _c.Idle(TimeSpan.FromMinutes(5.1), sleepEnabled: true, T0);
        Assert.Equal(Expression.Sleepy, At(0));
        _c.Idle(TimeSpan.Zero, sleepEnabled: true, T0.AddSeconds(1));
        Assert.Equal(Expression.Idle, At(1));
    }

    [Fact]
    public void Reminder_stays_until_nothing_is_pending()
    {
        _c.ReminderFired(T0);
        _c.SyncReminders(hasFiredPending: true, T0.AddSeconds(60));
        Assert.Equal(Expression.Reminder, At(60));
        _c.SyncReminders(hasFiredPending: false, T0.AddSeconds(61));
        Assert.Equal(Expression.Idle, At(61));
    }
}

public class MediaPolicyTests
{
    private static readonly NowPlaying PlayingSpotify = new("spotify", "A", "x", "", 10, 100, true);
    private static readonly NowPlaying PausedBrowser = new("browser", "B", "y", "", 5, 50, false);

    [Fact]
    public void Resolve_prefers_playing_then_last_active()
    {
        Assert.Equal(new(MediaState.NoPlayer, null), MediaPolicy.Resolve([], null));
        Assert.Equal(new(MediaState.Playing, PlayingSpotify), MediaPolicy.Resolve([PausedBrowser, PlayingSpotify], "browser"));
        var pausedSpotify = PlayingSpotify with { IsPlaying = false };
        Assert.Equal(new(MediaState.Paused, PausedBrowser), MediaPolicy.Resolve([pausedSpotify, PausedBrowser], "browser"));
        Assert.Equal(new(MediaState.Paused, pausedSpotify), MediaPolicy.Resolve([pausedSpotify, PausedBrowser], null));
        Assert.Equal(new(MediaState.NothingPlaying, null), MediaPolicy.Resolve([PlayingSpotify with { Title = " " }], null));
    }

    [Fact]
    public void Music_expression_only_while_playing()
    {
        Assert.True(MediaPolicy.Resolve([PlayingSpotify], null).WantsMusicExpression);
        Assert.False(MediaPolicy.Resolve([PausedBrowser], null).WantsMusicExpression);
        Assert.False(MediaPolicy.Resolve([], null).WantsMusicExpression);
    }

    [Fact]
    public void Position_interpolation()
    {
        Assert.Equal(13, PlayingSpotify.PositionAfter(3));
        Assert.Equal(100, PlayingSpotify.PositionAfter(500));
        Assert.Equal(5, PausedBrowser.PositionAfter(30));
        Assert.Equal(0.1, PlayingSpotify.ProgressAfter(0));
        Assert.Null((PlayingSpotify with { Duration = null }).ProgressAfter(0));
        Assert.Equal(510, (PlayingSpotify with { Duration = null }).PositionAfter(500));
    }

    [Theory]
    [InlineData(0, "0:00")]
    [InlineData(65.9, "1:05")]
    [InlineData(3725, "1:02:05")]
    public void Clock_format(double seconds, string expected) => Assert.Equal(expected, MediaPolicy.Clock(seconds));

    [Fact]
    public void Summary_without_artist_is_the_title()
    {
        Assert.Equal("A · x", PlayingSpotify.Summary);
        Assert.Equal("A", (PlayingSpotify with { Artist = "" }).Summary);
    }
}

public class SystemStatusTests
{
    [Fact]
    public void Cpu_usage_from_sample_delta()
    {
        var a = new CpuTimes(Idle: 850, Kernel: 900, User: 100);
        var b = new CpuTimes(Idle: 1070, Kernel: 1140, User: 160); // +300 total, +220 idle
        FaceTestHelpers.Near(26.666, CpuTimes.Usage(a, b)!.Value, 0.01);
        Assert.Null(CpuTimes.Usage(b, a));
        Assert.Null(CpuTimes.Usage(a, a));
    }

    [Fact]
    public void Battery_low_rule()
    {
        Assert.True(new BatteryState(true, 15, false).IsLow);
        Assert.False(new BatteryState(true, 15, true).IsLow);
        Assert.False(new BatteryState(true, 16, false).IsLow);
        Assert.False(new BatteryState(true, null, false).IsLow);
        Assert.False(BatteryState.None.IsLow);
    }

    [Fact]
    public void Battery_from_power_status()
    {
        Assert.Equal(new BatteryState(true, 84, false), BatteryState.FromPowerStatus(0, 1, 84));
        Assert.Equal(new BatteryState(true, null, true), BatteryState.FromPowerStatus(1, 8, 255));
        Assert.Equal(BatteryState.None, BatteryState.FromPowerStatus(1, 128, 255));
        Assert.Equal(BatteryState.None, BatteryState.FromPowerStatus(1, 255, 255));
    }
}

public class FullscreenRulesTests
{
    private static readonly RectD Screen = new(0, 0, 1920, 1080);

    [Fact]
    public void Borderless_fullscreen_game_detected() =>
        Assert.True(FullscreenRules.IsFullscreen(Screen, Screen, isOwnOrShell: false, hasCaption: false));

    [Fact]
    public void Maximized_own_and_shell_windows_ignored()
    {
        Assert.False(FullscreenRules.IsFullscreen(new RectD(0, 0, 1920, 1032), Screen, false, false)); // taskbar visible
        Assert.False(FullscreenRules.IsFullscreen(new RectD(-8, -8, 1936, 1096), Screen, false, hasCaption: true));
        Assert.False(FullscreenRules.IsFullscreen(Screen, Screen, isOwnOrShell: true, false));
    }

    [Fact]
    public void Secondary_screen_coordinates()
    {
        var second = new RectD(-2560, -200, 2560, 1440);
        Assert.True(FullscreenRules.IsFullscreen(second, second, false, false));
        Assert.False(FullscreenRules.IsFullscreen(second, Screen, false, false));
    }
}

public class ReminderUiTests
{
    private static readonly TimeZoneInfo Ub = TimeZoneInfo.CreateCustomTimeZone("UB", TimeSpan.FromHours(8), "UB", "UB");

    [Fact]
    public void Calendar_starts_monday()
    {
        var g = CalendarMonth.Grid(2026, 11); // 1 November 2026 is a Sunday
        Assert.Equal(42, g.Count);
        Assert.Equal(new DateOnly(2026, 10, 26), g[0]);
        Assert.Equal(new DateOnly(2026, 11, 1), g[6]);
        Assert.Equal(new DateOnly(2026, 12, 6), g[^1]);
        Assert.Equal(new DateOnly(2027, 2, 1), CalendarMonth.Grid(2027, 2)[0]); // a Monday
    }

    [Fact]
    public void Month_shift()
    {
        Assert.Equal((2027, 1), CalendarMonth.Shift(2026, 12, 1));
        Assert.Equal((2025, 12), CalendarMonth.Shift(2026, 1, -1));
        Assert.Equal((2026, 5), CalendarMonth.Shift(2026, 5, 0));
    }

    [Theory]
    [InlineData("9:05", 9, 5)]
    [InlineData("09:05", 9, 5)]
    [InlineData("0905", 9, 5)]
    [InlineData("21", 21, 0)]
    [InlineData("7.30", 7, 30)]
    public void Parse_time(string text, int h, int m) =>
        Assert.Equal(new DateTimeOffset(2026, 11, 20, h, m, 0, TimeSpan.FromHours(8)),
            ReminderInput.ParseTime(text, new DateOnly(2026, 11, 20), Ub));

    [Theory]
    [InlineData("24:00")]
    [InlineData("12:60")]
    [InlineData("ab")]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("1:2:3")]
    [InlineData("-1:30")]
    [InlineData("123")]
    public void Parse_time_rejects(string? text) =>
        Assert.Null(ReminderInput.ParseTime(text, new DateOnly(2026, 11, 20), Ub));

    [Fact]
    public void Parse_time_follows_daylight_saving()
    {
        var start = TimeZoneInfo.TransitionTime.CreateFixedDateRule(new DateTime(1, 1, 1, 2, 0, 0), 3, 29);
        var end = TimeZoneInfo.TransitionTime.CreateFixedDateRule(new DateTime(1, 1, 1, 3, 0, 0), 10, 25);
        var rule = TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(new DateTime(2026, 1, 1), new DateTime(2026, 12, 31),
            TimeSpan.FromHours(1), start, end);
        var zone = TimeZoneInfo.CreateCustomTimeZone("T", TimeSpan.FromHours(1), "T", "T", "TS", [rule]);

        Assert.Equal(TimeSpan.FromHours(1), ReminderInput.ParseTime("9:00", new DateOnly(2026, 3, 28), zone)!.Value.Offset);
        Assert.Equal(TimeSpan.FromHours(2), ReminderInput.ParseTime("9:00", new DateOnly(2026, 3, 30), zone)!.Value.Offset);
        Assert.Null(ReminderInput.ParseTime("2:30", new DateOnly(2026, 3, 29), zone)); // the clock jumps over it
    }
}

public class AlertQueueTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 18, 9, 0, 0, TimeSpan.Zero);
    private readonly ReminderBook _book = new();
    private readonly AlertQueue _queue;

    public AlertQueueTests() => _queue = new AlertQueue(_book);

    private Reminder Fire(string title)
    {
        var r = _book.Add(title, T0.AddMinutes(1), T0);
        _book.CollectDue(T0.AddMinutes(1));
        _queue.Enqueue(r.Id);
        return r;
    }

    [Fact]
    public void Shows_one_at_a_time_in_order()
    {
        var (a, b) = (Fire("A"), Fire("B"));
        Assert.Same(a, _queue.Current);
        _book.Complete(a.Id);
        Assert.True(_queue.Refresh());
        Assert.Same(b, _queue.Current);
        _book.Snooze(b.Id, T0, TimeSpan.FromMinutes(5));
        Assert.True(_queue.Refresh());
        Assert.Null(_queue.Current);
    }

    /// <summary>Regression for defect D2: an alert resolved in the panel blocked every later alert.</summary>
    [Fact]
    public void Resolving_elsewhere_does_not_block_later_alerts()
    {
        var a = Fire("A");
        _book.Remove(a.Id); // done in the Reminders tab, not on the alert bar
        _queue.Refresh();
        var b = Fire("B");
        Assert.Same(b, _queue.Current);
    }

    [Fact]
    public void Resolved_while_waiting_is_skipped()
    {
        var (a, b, c) = (Fire("A"), Fire("B"), Fire("C"));
        _book.Complete(b.Id);
        _book.Complete(a.Id);
        _queue.Refresh();
        Assert.Same(c, _queue.Current);
    }

    [Fact]
    public void Same_reminder_is_queued_once_and_can_return_after_snooze()
    {
        var a = Fire("A");
        _queue.Enqueue(a.Id);
        _book.Snooze(a.Id, T0, TimeSpan.FromMinutes(5));
        _queue.Refresh();
        Assert.Null(_queue.Current);
        _book.CollectDue(T0.AddMinutes(6));
        _queue.Enqueue(a.Id);
        Assert.Same(a, _queue.Current);
    }
}
