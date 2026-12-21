using DeskBot.Core.Expressions;

namespace DeskBot.Core.Tests;

// Port of FrameDemandTests.swift.
public class FrameDemandTests
{
    /// <summary>0.5 puts the first blink at 1.5 s and the first idle look at 6 s.</summary>
    private static FaceAnimator Animator(FaceAnimatorSettings? s = null) => new(s, () => 0.5);

    private static void Run(FaceAnimator a, double seconds, double fps = 60) =>
        a.Run((int)(seconds * fps), fps, FaceAnimator.MaxIdleFrameDt);

    [Fact]
    public void Calm_idle_is_idle()
    {
        var a = Animator();
        Assert.Equal(FaceFrameDemand.Idle, a.FrameDemand);
        Run(a, 1);
        Assert.Equal(FaceFrameDemand.Idle, a.FrameDemand);
    }

    [Fact]
    public void Transition_and_click_are_active()
    {
        var a = Animator();
        a.SetExpression(Expression.Surprised);
        Assert.Equal(FaceFrameDemand.Active, a.FrameDemand);
        Run(a, 1);
        Assert.Equal(FaceFrameDemand.Idle, a.FrameDemand);
        a.Pulse();
        Assert.Equal(FaceFrameDemand.Active, a.FrameDemand);
    }

    [Fact]
    public void Upcoming_blink_wakes_before_it_starts()
    {
        var a = Animator();
        Run(a, 1.3);
        Assert.Equal(FaceFrameDemand.Idle, a.FrameDemand);
        Run(a, 0.1);
        Assert.Equal(FaceFrameDemand.Active, a.FrameDemand);
        Run(a, 0.4);
        Assert.False(a.Blink.IsBlinking);
        Assert.Equal(FaceFrameDemand.Idle, a.FrameDemand);
    }

    [Fact]
    public void Cursor_move_is_active_until_eyes_settle()
    {
        var a = Animator();
        a.SetCursor(300, 0);
        Assert.Equal(FaceFrameDemand.Active, a.FrameDemand);
        Run(a, 1.2);
        Assert.Equal(FaceFrameDemand.Idle, a.FrameDemand);
    }

    [Fact]
    public void Overlays_pick_rate()
    {
        var a = Animator();
        a.SetExpression(Expression.Sleepy);
        Run(a, 0.5);
        Assert.Equal(FaceFrameDemand.Ambient, a.FrameDemand);
        a.SetExpression(Expression.Processing);
        Run(a, 0.5);
        Assert.Equal(FaceFrameDemand.Active, a.FrameDemand);
        a.SetExpression(Expression.Music); // slow overlay, but it bounces
        Run(a, 0.5);
        Assert.Equal(FaceFrameDemand.Active, a.FrameDemand);
    }

    [Fact]
    public void Idle_wander_is_gentle_30fps()
    {
        var a = new FaceAnimator(random: () => 0.9);
        Run(a, 5.7);
        Assert.Equal(FaceFrameDemand.Idle, a.FrameDemand);
        Run(a, 0.2);
        Assert.Equal(FaceFrameDemand.Gentle, a.FrameDemand);
        Run(a, 0.3);
        Assert.Equal(FaceFrameDemand.Gentle, a.FrameDemand);
        a.SetCursor(-300, 0);
        Assert.Equal(FaceFrameDemand.Active, a.FrameDemand);
    }

    [Fact]
    public void Matrix_rain_is_gentle_but_blink_still_full()
    {
        var a = Animator(new() { ContinuousTheme = true });
        Assert.Equal(FaceFrameDemand.Gentle, a.FrameDemand);
        Run(a, 1.4);
        Assert.Equal(FaceFrameDemand.Active, a.FrameDemand);
    }

    [Fact]
    public void Low_frame_rate_keeps_real_time()
    {
        var a = Animator();
        Run(a, 3, fps: 10);
        FaceTestHelpers.Near(3, a.Time);
        var b = Animator();
        b.Step(5);
        Assert.Equal(FaceAnimator.MaxFrameDt, b.Time);
    }

    [Fact]
    public void Intervals()
    {
        Assert.Equal(0.1, FaceFrameDemand.Idle.Interval(false));
        Assert.Equal(0.05, FaceFrameDemand.Ambient.Interval(false));
        Assert.Equal(1.0 / 30, FaceFrameDemand.Gentle.Interval(false));
        Assert.Null(FaceFrameDemand.Active.Interval(false));
        Assert.Equal(1.0 / 30, FaceFrameDemand.Active.Interval(true));
    }
}
