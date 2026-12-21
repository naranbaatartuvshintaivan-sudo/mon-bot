using DeskBot.Core.Expressions;
using DeskBot.Core.Geometry;

namespace DeskBot.Core.Tests;

// Port of FaceAnimationTests.swift. Test names follow the Swift names.

internal static class FaceTestHelpers
{
    /// <summary>Random numbers from a fixed, repeating list.</summary>
    public static Func<double> Fixed(params double[] values)
    {
        var i = 0;
        return () => values[i++ % values.Length];
    }

    public static void Run(this FaceAnimator a, int frames, double fps = 60, double maxDt = FaceAnimator.MaxFrameDt)
    {
        for (var i = 0; i < frames; i++) a.Step(1 / fps, maxDt);
    }

    public static void Near(double expected, double actual, double eps = 1e-9) =>
        Assert.InRange(actual, expected - eps, expected + eps);
}

public class LookSmoothingTests
{
    [Fact]
    public void Frame_rate_independent()
    {
        Vec2 Run(int fps)
        {
            var v = Vec2.Zero;
            for (var i = 0; i < fps; i++) v = EyeMath.SmoothToward(v, new Vec2(0.8, -0.3), 1.0 / fps, 7.5);
            return v;
        }
        var (a, b, c) = (Run(30), Run(60), Run(144));
        FaceTestHelpers.Near(a.X, b.X);
        FaceTestHelpers.Near(b.X, c.X);
        FaceTestHelpers.Near(a.Y, b.Y);
        FaceTestHelpers.Near(b.Y, c.Y);
    }

    [Fact]
    public void Converges_exponentially_with_rate_7_5()
    {
        var v = Vec2.Zero;
        for (var i = 0; i < 60; i++) v = EyeMath.SmoothToward(v, new Vec2(1, 0), 1.0 / 60, 7.5);
        FaceTestHelpers.Near(Math.Exp(-7.5), 1 - v.X);
    }

    [Fact]
    public void Zero_dt_does_nothing() =>
        Assert.Equal(new Vec2(0.2, 0.1), EyeMath.SmoothToward(new Vec2(0.2, 0.1), new Vec2(1, 1), 0, 7.5));

    [Fact]
    public void Animator_looks_toward_cursor()
    {
        var a = new FaceAnimator(random: () => 0.5);
        a.SetCursor(400, 0);
        a.Run(120);
        FaceTestHelpers.Near(EyeMath.LookVector(400, 0, FaceAnimator.LookRange).X, a.Look.X, 1e-3);
        FaceTestHelpers.Near(0, a.Look.Y);
    }

    [Fact]
    public void Reduced_motion_scales_look()
    {
        var a = new FaceAnimator(new() { ReducedMotion = true }, () => 0.5);
        a.SetCursor(4000, 0);
        a.Run(120);
        FaceTestHelpers.Near(0.6, a.Look.X, 1e-3);
    }

    [Fact]
    public void Idle_wander_when_cursor_stale()
    {
        var a = new FaceAnimator(random: () => 0.9);
        a.Run(60 * 7); // the first idle look starts at 6 s: (0.9 * 2 - 1) * 0.75 = 0.6
        Assert.True(a.Look.X > 0.3);
    }
}

public class BlinkSchedulerTests
{
    [Fact]
    public void Openness_curve()
    {
        Assert.Equal(1, EyeMath.BlinkOpenness(0));
        FaceTestHelpers.Near(0.08, EyeMath.BlinkOpenness(0.5));
        Assert.Equal(1, EyeMath.BlinkOpenness(1));
    }

    [Theory]
    [InlineData(0.05, 0.9, false, 1, 0.18)] // double blink
    [InlineData(0.5, 0, false, 1, 2.4)]
    [InlineData(0.5, 1, false, 1, 6.0)]
    [InlineData(0.5, 0, true, 1, 2.4 * 1.8)]
    [InlineData(0.5, 0, false, 2, 1.2)]
    public void Interval_matches_swift(double r1, double r2, bool sleepy, double frequency, double expected) =>
        FaceTestHelpers.Near(expected, BlinkScheduler.Interval(r1, r2, sleepy, frequency));

    [Fact]
    public void First_blink_at_1_5s_lasts_0_16s()
    {
        var b = new BlinkScheduler();
        var closedAt = new List<double>();
        for (var i = 0; i < 200; i++)
        {
            var t = i * 0.01;
            b.Update(t, true, false, 1, () => 0.5);
            if (b.Openness < 1) closedAt.Add(t);
        }
        Assert.InRange(closedAt[0], 1.5, 1.52);
        Assert.True(closedAt[^1] < 1.5 + 0.16 + 0.01);
        Assert.InRange(b.NextBlink, 1.66 + 4.1, 1.66 + 4.3); // 2.4 + 0.5 * 3.6
    }

    [Fact]
    public void Double_blink_reschedules_in_0_18s()
    {
        var b = new BlinkScheduler();
        var t = 1.5;
        b.Update(t, true, false, 1, () => 0.05);
        while (b.IsBlinking) b.Update(t += 0.01, true, false, 1, () => 0.05);
        FaceTestHelpers.Near(0.18, b.NextBlink - t);
    }

    [Theory]
    [InlineData(Expression.Processing)]
    [InlineData(Expression.Error)]
    [InlineData(Expression.Listening)]
    public void Overlay_expressions_never_blink(Expression e)
    {
        Assert.False(BlinkScheduler.CanBlink(e));
        Assert.True(BlinkScheduler.CanBlink(Expression.Idle) && BlinkScheduler.CanBlink(Expression.Sleepy));
        var a = new FaceAnimator(random: () => 0.5);
        a.SetExpression(e);
        for (var i = 0; i < 60 * 20; i++)
        {
            a.Step(1.0 / 60);
            Assert.Equal(1, a.Blink.Openness);
        }
    }

    [Fact]
    public void Pull_forward_only_moves_earlier()
    {
        var b = new BlinkScheduler();
        b.PullForward(5);
        Assert.Equal(1.5, b.NextBlink);
        b.PullForward(0.3);
        Assert.Equal(0.3, b.NextBlink);
    }
}

public class FaceAnimatorTests
{
    [Fact]
    public void Transition_completes_in_0_24s()
    {
        var a = new FaceAnimator(random: () => 0.5);
        a.SetExpression(Expression.Happy);
        a.Run(15); // 0.25 s
        Assert.Equal(FaceLibrary.For(Expression.Happy), a.CurrentParameters);
    }

    [Fact]
    public void Switching_mid_transition_does_not_jump()
    {
        var a = new FaceAnimator(random: () => 0.5);
        a.SetExpression(Expression.Surprised);
        a.Run(6);
        var before = a.CurrentParameters;
        a.SetExpression(Expression.Sad);
        Assert.Equal(before, a.CurrentParameters);
    }

    [Fact]
    public void Dt_is_clamped_to_50ms()
    {
        var a = new FaceAnimator(random: () => 0.5);
        a.Step(2);
        FaceTestHelpers.Near(0.05, a.Time);
        var fast = new FaceAnimator(new() { AnimationSpeed = 2 }, () => 0.5);
        fast.Step(0.01);
        FaceTestHelpers.Near(0.02, fast.Time);
    }

    [Fact]
    public void Notice_when_cursor_within_170()
    {
        var a = new FaceAnimator(random: () => 0.5);
        a.SetCursor(300, 0);
        Assert.False(a.IsCursorNear);
        a.Run(60);
        Assert.True(a.Notice < 0.01);

        a.SetCursor(100, 50);
        Assert.True(a.IsCursorNear);
        var blinked = false;
        for (var i = 0; i < 60; i++)
        {
            a.Step(1.0 / 60);
            blinked |= a.Blink.IsBlinking;
        }
        Assert.True(a.Notice > 0.99);
        Assert.True(blinked);
    }

    [Fact]
    public void Tiny_cursor_moves_ignored()
    {
        var a = new FaceAnimator(random: () => 0.5);
        a.SetCursor(10, 10);
        a.SetCursor(10.3, 10.3);
        Assert.Equal(new Vec2(10, 10), a.Cursor);
    }

    [Fact]
    public void Sleepy_and_new_message_override_look()
    {
        var a = new FaceAnimator(random: () => 0.5);
        a.SetCursor(-400, 0);
        a.SetExpression(Expression.NewMessage);
        a.Run(120);
        FaceTestHelpers.Near(0.85, a.Look.X, 1e-3);
        FaceTestHelpers.Near(-0.6, a.Look.Y, 1e-3);
    }

    [Fact]
    public void Glitch_only_with_glitch_theme()
    {
        var a = new FaceAnimator(random: () => 0.5);
        var b = new FaceAnimator(new() { GlitchTheme = true }, () => 0.5);
        bool aGlitched = false, bGlitched = false;
        for (var i = 0; i < 600; i++)
        {
            a.Step(1.0 / 60);
            b.Step(1.0 / 60);
            aGlitched |= a.IsGlitching;
            bGlitched |= b.IsGlitching;
        }
        Assert.False(aGlitched);
        Assert.True(bGlitched);
    }
}

public class FaceLayoutTests
{
    private static FaceLayout Layout(Vec2 look = default) =>
        new(new SizeD(112, 32), FaceLibrary.For(Expression.Idle), EyeShape.Rounded, 1, 1, look, 0, 0, 0, false, false);

    [Fact]
    public void Base_sizes_match_swift()
    {
        var l = Layout();
        FaceTestHelpers.Near(32 * 0.62, l.BaseHeight);
        FaceTestHelpers.Near(32 * 0.62 * 0.8, l.BaseWidth);
        FaceTestHelpers.Near(l.BaseWidth * 1.95, l.Spacing);
        FaceTestHelpers.Near(56, (l.Left.Center.X + l.Right.Center.X) / 2);
    }

    [Fact]
    public void Look_shifts_eyes()
    {
        var l = Layout(new Vec2(1, 0));
        FaceTestHelpers.Near(56 + l.BaseWidth * 0.6, l.Center.X);
    }

    [Fact]
    public void Lid_cuts_top_and_angry_is_mirrored()
    {
        var c = new Vec2(50, 50);
        var plain = new EyeGeometry(c, 20, 30, 5, 0, 0, 0, -1);
        Assert.Equal(new RectD(40, 35, 20, 30), plain.Bounds);
        Assert.True(plain.Contains(new Vec2(50, 35.1)));
        Assert.False(plain.Contains(new Vec2(40.2, 35.2))); // rounded corner

        var lid = new EyeGeometry(c, 20, 30, 5, 0.4, 0, 0, -1);
        Assert.False(lid.Contains(new Vec2(50, 46.9)));
        Assert.True(lid.Contains(new Vec2(50, 47.1))); // 35 + 0.4 * 30

        var left = new EyeGeometry(c, 20, 30, 0, 0.4, 24, 0, -1);
        Assert.True(left.Contains(new Vec2(41, 46)));   // outer side stays open
        Assert.False(left.Contains(new Vec2(59, 50)));  // inner side is covered
        var right = new EyeGeometry(c, 20, 30, 0, 0.4, 24, 0, 1);
        Assert.True(right.Contains(new Vec2(59, 46)));
        Assert.False(right.Contains(new Vec2(41, 50)));
    }

    [Fact]
    public void Bottom_cut_makes_happy_arch()
    {
        var happy = new EyeGeometry(new Vec2(50, 50), 20, 30, 5, 0, 0, 0.55, -1);
        Assert.False(happy.Contains(new Vec2(50, 50)));
        Assert.True(happy.Contains(new Vec2(50, 37)));
    }
}

public class FaceColorTests
{
    [Fact]
    public void Mix_uses_bankers_rounding()
    {
        Assert.Equal(128, Rgba.Mix(new(0, 0, 0), new(255, 255, 255), 0.5).R);
        var m = Rgba.Mix(new(1, 2, 0), new(2, 3, 0), 0.5);
        Assert.Equal(2, m.R);
        Assert.Equal(2, m.G);
    }

    [Fact]
    public void Brighten_truncates_below_one_and_whitens_above()
    {
        Assert.Equal(new Rgba(28, 123, 140), Rgba.Brighten(Rgba.Classic, 0.55));
        Assert.Equal(Rgba.Classic, Rgba.Brighten(Rgba.Classic, 1));
        Assert.True(Rgba.Brighten(Rgba.Classic, 1.3).R > 0x33);
    }

    [Fact]
    public void Semantic_colors_win()
    {
        Assert.Equal(Rgba.FromArgb(FaceLibrary.Red),
            FacePalette.ColorOf(FaceLibrary.For(Expression.Angry), FaceTheme.Matrix, 0, "#000000"));
        Assert.Equal(new Rgba(0x33, 0xE1, 0xFF),
            FacePalette.ColorOf(FaceLibrary.For(Expression.Idle), FaceTheme.Classic, 0, "#000000"));
    }

    [Fact]
    public void Hex_and_hsv()
    {
        Assert.Equal(new Rgba(0xFF, 0x2E, 0x88), Rgba.ParseHex("#FF2E88"));
        Assert.Equal(Rgba.Classic, Rgba.ParseHex("nope"));
        Assert.Equal(new Rgba(255, 0, 0), Rgba.Hsv(0, 1, 1));
        Assert.Equal(new Rgba(0, 255, 0), Rgba.Hsv(120, 1, 1));
        Assert.Equal(new Rgba(0, 0, 255), Rgba.Hsv(-120, 1, 1));
    }
}
