using DeskBot.Core.Geometry;
using DeskBot.Core.Island;

namespace DeskBot.Core.Tests;

// Port of IslandModeTests.swift and IslandLayoutTests.swift (Y is flipped: Windows grows downward).

public class IslandModeMachineTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 18, 9, 0, 0, TimeSpan.Zero);
    private readonly IslandModeMachine _m = new();

    private static DateTimeOffset At(double s) => T0.AddSeconds(s);
    private void Enter(double s) => _m.Pointer(true, At(s), TimeSpan.FromMilliseconds(120), TimeSpan.FromMilliseconds(700));
    private void Leave(double s) => _m.Pointer(false, At(s), TimeSpan.FromMilliseconds(120), TimeSpan.FromMilliseconds(700));

    [Fact]
    public void Hover_after_delay_and_collapse_after_leave()
    {
        Enter(0);
        Assert.Null(_m.Tick(At(0.1), false));
        Assert.Equal(IslandMode.Collapsed, _m.Mode);
        Assert.Equal(IslandMode.Hover, _m.Tick(At(0.13), false));
        Leave(1);
        Assert.Null(_m.Tick(At(1.6), false));
        Assert.Equal(IslandMode.Collapsed, _m.Tick(At(1.71), false));
    }

    [Fact]
    public void Quick_pass_does_not_hover()
    {
        Enter(0);
        Leave(0.05);
        Assert.Null(_m.Tick(At(1), false));
        Assert.Equal(IslandMode.Collapsed, _m.Mode);
    }

    [Fact]
    public void Reenter_cancels_collapse()
    {
        _m.Set(IslandMode.Hover);
        Enter(0);
        Leave(1);
        Enter(1.3);
        Assert.Null(_m.Tick(At(5), false));
        Assert.Equal(IslandMode.Hover, _m.Mode);
    }

    [Fact]
    public void Click_cycle()
    {
        Assert.Equal(IslandMode.Expanded, _m.Click());
        Assert.Equal(IslandMode.Collapsed, _m.Click());
        _m.Set(IslandMode.Hover);
        Assert.Equal(IslandMode.Expanded, _m.Click());
        _m.ShowAlert();
        Assert.Equal(IslandMode.Expanded, _m.Click());
    }

    [Fact]
    public void Expanded_uses_at_least_900ms_and_respects_pin()
    {
        Enter(0);
        _m.Click();
        Leave(1);
        Assert.Null(_m.Tick(At(1.8), false));
        Assert.Null(_m.Tick(At(1.91), pinned: true));
        Assert.Equal(IslandMode.Expanded, _m.Mode);

        Enter(2);
        Leave(3);
        Assert.Null(_m.Tick(At(4), false, textFocused: true));
        Enter(4);
        Leave(5);
        Assert.Equal(IslandMode.Collapsed, _m.Tick(At(6), false));
    }

    [Fact]
    public void Escape_ignores_pin_but_outside_click_does_not()
    {
        _m.Click();
        Assert.Null(_m.OutsideClick(pinned: true));
        Assert.Equal(IslandMode.Expanded, _m.Mode);
        Assert.Equal(IslandMode.Collapsed, _m.OutsideClick(pinned: false));
        _m.Click();
        Assert.Equal(IslandMode.Collapsed, _m.Escape());
        Assert.Null(_m.Escape());
    }

    [Fact]
    public void Alert_stays_until_finished()
    {
        _m.ShowAlert();
        Enter(0);
        Leave(1);
        Assert.Null(_m.Tick(At(10), false));
        Assert.Null(_m.OutsideClick(false));
        Assert.Equal(IslandMode.Alert, _m.Mode);
        _m.FinishAlert();
        Assert.Equal(IslandMode.Collapsed, _m.Mode);

        _m.ShowAlert();
        Enter(11);
        _m.FinishAlert();
        Assert.Equal(IslandMode.Hover, _m.Mode);
    }
}

public class IslandSizingTests
{
    [Fact]
    public void Sizes_match_swift()
    {
        var s = IslandSizing.From(new());
        Assert.Equal(new SizeD(190, 34), s.Size(IslandMode.Collapsed));
        Assert.Equal(new SizeD(360, 42), s.Size(IslandMode.Hover));
        Assert.Equal(new SizeD(400, 100), s.Size(IslandMode.Alert));
        Assert.Equal(new SizeD(640, 420), s.Size(IslandMode.Expanded));
        FaceTestHelpers.Near(114, s.FaceWidth(IslandMode.Collapsed));
        Assert.Equal(124, s.FaceWidth(IslandMode.Expanded));
    }
}

public class IslandEasingTests
{
    [Fact]
    public void Endpoints_and_overshoot()
    {
        FaceTestHelpers.Near(0, IslandEasing.BackOut(0), 1e-12);
        FaceTestHelpers.Near(1, IslandEasing.BackOut(1), 1e-12);
        Assert.Equal(0, IslandEasing.CubicOut(0));
        Assert.Equal(1, IslandEasing.CubicOut(1));
        Assert.Equal(0.875, IslandEasing.CubicOut(0.5));
        Assert.InRange(Enumerable.Range(0, 101).Max(i => IslandEasing.BackOut(i / 100.0)), 1.0001, 1.06);
    }
}

public class IslandPlacementTests
{
    private static readonly SizeD Pill = new(190, 34);
    private static MonitorGeometry Monitor(double x, double y, double w, double h, double scale = 1) =>
        new("m", new RectD(x, y, w, h), scale, IsPrimary: true);

    [Fact]
    public void No_notch_is_top_center_pill() =>
        Assert.Equal(new RectD(1025, 0, 190, 34), IslandPlacement.Place(Monitor(0, 0, 2240, 1260), Pill).Island);

    [Fact]
    public void Offset_is_clamped_to_screen()
    {
        var m = Monitor(0, 0, 2240, 1260);
        Assert.Equal(2240, IslandPlacement.Place(m, Pill, offsetXDip: 99_999).Island.Right);
        Assert.Equal(0, IslandPlacement.Place(m, Pill, offsetXDip: -99_999).Island.X);
        Assert.Equal(1260, IslandPlacement.Place(m, Pill, topOffsetDip: 99_999).Island.Bottom);
    }

    [Fact]
    public void Secondary_screen_origin()
    {
        var r = IslandPlacement.Place(Monitor(-1920, -200, 1920, 1080), Pill).Island;
        Assert.Equal(-960, r.MidX);
        Assert.Equal(-200, r.Y);
    }

    [Fact]
    public void Expanded_never_wider_than_screen()
    {
        var r = IslandPlacement.Place(Monitor(0, 0, 500, 400), new SizeD(640, 420), padding: new(28, 30));
        Assert.Equal(new RectD(0, 0, 500, 400), r.Island);
        Assert.Equal(new RectD(-28, 0, 556, 430), r.Window);
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(1.75)]
    public void Stays_centered_at_every_scale(double scale)
    {
        var m = Monitor(-2560, 300, 2560, 1440, scale);
        var r = IslandPlacement.Place(m, Pill, topOffsetDip: 10, padding: new(28, 30));
        Assert.InRange(r.Island.MidX, -1280.5, -1279.5);
        FaceTestHelpers.Near(300 + 10 * scale, r.Island.Y, 0.5);
        FaceTestHelpers.Near(190 * scale, r.Island.Width, 0.5);
        Assert.Equal(r.Island.MidX, r.Window.MidX);
        Assert.All(new[] { r.Window.X, r.Window.Y, r.Window.Width, r.Window.Height }, v => Assert.Equal(Math.Round(v), v));
    }

    [Fact]
    public void Snaps_to_center_and_top() =>
        Assert.Equal((0, 0), IslandPlacement.Snap(Monitor(0, 0, 2240, 1260), new Vec2(1120 + 17, 13)));

    [Fact]
    public void Keeps_free_position() =>
        Assert.Equal((300, 80), IslandPlacement.Snap(Monitor(0, 0, 2240, 1260), new Vec2(1120 + 300.4, 80)));

    [Fact]
    public void Above_screen_clamps_to_top() =>
        Assert.Equal(0, IslandPlacement.Snap(Monitor(0, 0, 2240, 1260), new Vec2(500, -40)).TopOffset);

    [Fact]
    public void Snap_is_relative_to_secondary_screen() =>
        Assert.Equal((-250, 40), IslandPlacement.Snap(Monitor(-1920, -200, 1920, 1080), new Vec2(-960 - 250, -160)));

    [Fact]
    public void Snap_then_place_returns_to_the_same_spot_at_150_percent()
    {
        var m = Monitor(0, 0, 2880, 1800, 1.5);
        var (x, top) = IslandPlacement.Snap(m, new Vec2(1440 + 300, 90));
        Assert.Equal((200, 60), (x, top));
        var r = IslandPlacement.Place(m, Pill, x, top).Island;
        FaceTestHelpers.Near(1740, r.MidX, 0.5);
        Assert.Equal(90, r.Y);
    }

    [Fact]
    public void Unplugged_monitor_falls_back_to_primary()
    {
        var a = new MonitorGeometry("a", new RectD(-1920, 0, 1920, 1080), 1);
        var b = new MonitorGeometry("b", new RectD(0, 0, 1920, 1080), 1, IsPrimary: true);
        Assert.Same(a, IslandPlacement.Resolve([a, b], "a"));
        Assert.Same(b, IslandPlacement.Resolve([a, b], "gone"));
        Assert.Same(b, IslandPlacement.Resolve([a, b], ""));
        Assert.Null(IslandPlacement.Resolve([], "a"));
    }
}

public class IslandVisibilityPolicyTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 18, 9, 0, 0, TimeSpan.Zero);
    private static readonly RectD Island = new(1025, 0, 190, 34);
    private static readonly Vec2 Far = new(200, 860);
    private static readonly Vec2 AtTopEdge = new(1240, 1); // within 40 of the pill's side
    private static readonly ForegroundWindow Maximized = new(new RectD(0, 0, 2240, 1220), true);

    private readonly IslandVisibilityPolicy _p = new();

    private bool Auto(double s, Vec2 cursor, IslandMode mode = IslandMode.Collapsed)
    {
        _p.Update(T0.AddSeconds(s), IslandVisibility.AutoHide, mode, false, cursor, Island);
        return _p.IsTucked;
    }

    private bool Dodge(double s, Vec2 cursor, ForegroundWindow? fg, IslandMode mode = IslandMode.Collapsed, bool pinned = false)
    {
        _p.Update(T0.AddSeconds(s), IslandVisibility.SmartDodge, mode, pinned, cursor, Island, fg);
        return _p.IsTucked;
    }

    [Fact]
    public void Hides_after_delay_and_peeks_back_at_top_edge()
    {
        Assert.False(Auto(0, Far));
        Assert.False(Auto(2.4, Far));
        Assert.True(Auto(2.6, Far));
        Assert.True(Auto(3, new Vec2(1120, 25)));  // where the pill used to be
        Assert.False(Auto(4, AtTopEdge));
    }

    [Fact]
    public void Disabled_or_not_collapsed_never_hides()
    {
        _p.Update(T0, IslandVisibility.AlwaysShow, IslandMode.Collapsed, false, Far, Island, Maximized);
        _p.Update(T0.AddSeconds(10), IslandVisibility.AlwaysShow, IslandMode.Collapsed, false, Far, Island, Maximized);
        Assert.False(_p.IsTucked);
        Assert.False(Auto(20, Far, IslandMode.Expanded));
        Assert.False(Auto(30, Far, IslandMode.Expanded));
        Assert.False(Auto(31, Far)); // the 2.5 s start when it collapses
    }

    [Fact]
    public void Dodges_a_maximized_window_at_once_and_returns_when_it_leaves()
    {
        Assert.False(Dodge(0, Far, null));
        Assert.True(Dodge(0.1, Far, Maximized));
        Assert.False(Dodge(0.2, Far, null));
    }

    [Fact]
    public void Dodges_only_windows_that_overlap_on_the_same_monitor()
    {
        Assert.False(Dodge(0, Far, new(new RectD(100, 100, 800, 600), false)));
        Assert.False(Dodge(1, Far, Maximized with { OnIslandMonitor = false }));
        Assert.True(Dodge(2, Far, new(new RectD(1000, 20, 800, 600), false)));
    }

    [Fact]
    public void Reveal_needs_a_short_rest_at_the_edge()
    {
        Assert.True(Dodge(0, Far, Maximized));
        Assert.True(Dodge(1.0, AtTopEdge, Maximized));
        Assert.True(Dodge(1.1, AtTopEdge, Maximized));
        Assert.True(Dodge(1.12, Far, Maximized));       // passed by
        Assert.True(Dodge(1.2, AtTopEdge, Maximized));  // the dwell starts over
        Assert.False(Dodge(1.36, AtTopEdge, Maximized));
        Assert.False(Dodge(3.8, Far, Maximized));       // stays 2.5 s after the cursor leaves
        Assert.True(Dodge(3.9, Far, Maximized));
    }

    [Fact]
    public void Never_tucks_while_open_alerting_or_pinned()
    {
        Assert.False(Dodge(0, Far, Maximized, IslandMode.Expanded));
        Assert.False(Dodge(10, Far, Maximized, IslandMode.Alert));
        Assert.False(Dodge(20, Far, Maximized, pinned: true));
        Assert.False(Dodge(22, Far, Maximized)); // grace period after unpinning
        Assert.True(Dodge(23, Far, Maximized));
    }

    [Fact]
    public void Zones_grow_with_the_display_scale()
    {
        var p = new IslandVisibilityPolicy();
        var island = new RectD(1000, 0, 380, 68);
        var cursor = new Vec2(1380 + 70, 14); // 35 DIP to the side, 7 DIP down at 200 %
        p.Update(T0, IslandVisibility.AutoHide, IslandMode.Collapsed, false, cursor, island, scale: 2);
        p.Update(T0.AddSeconds(9), IslandVisibility.AutoHide, IslandMode.Collapsed, false, cursor, island, scale: 2);
        Assert.False(p.IsTucked);
    }
}
