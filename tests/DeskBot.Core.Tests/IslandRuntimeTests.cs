using DeskBot.Core.Diagnostics;
using DeskBot.Core.Expressions;
using DeskBot.Core.Geometry;
using DeskBot.Core.Input;
using DeskBot.Core.Island;
using DeskBot.Core.Settings;
using Xunit;

namespace DeskBot.Core.Tests;

public class FramePacerTests
{
    /// <summary>Frames drawn in one second on a display with the given refresh rate.</summary>
    private static int Drawn(double refresh, FaceFrameDemand demand, bool performance = false)
    {
        var pacer = new FramePacer();
        var count = 0;
        for (var i = 0; i < 4 * refresh; i++)
            if (pacer.ShouldDraw(i / refresh, demand, performance)) count++;
        return (int)Math.Round(count / 4.0);
    }

    [Theory]
    [InlineData(60)]
    [InlineData(75)]
    [InlineData(120)]
    [InlineData(144)]
    [InlineData(240)]
    public void ActiveNeverExceeds60FpsAndStaysCloseToIt(double refresh) =>
        Assert.InRange(Drawn(refresh, FaceFrameDemand.Active), 57, 61);

    [Theory]
    [InlineData(60)]
    [InlineData(144)]
    public void PerformanceModeIs30FpsOnEveryDisplay(double refresh) =>
        Assert.InRange(Drawn(refresh, FaceFrameDemand.Active, performance: true), 28, 31);

    [Fact]
    public void GentleIs30Fps() => Assert.InRange(Drawn(144, FaceFrameDemand.Gentle), 28, 31);

    [Fact]
    public void AStallDoesNotCauseABurst()
    {
        var pacer = new FramePacer();
        Assert.True(pacer.ShouldDraw(0, FaceFrameDemand.Active, false));
        Assert.True(pacer.ShouldDraw(2, FaceFrameDemand.Active, false));
        Assert.False(pacer.ShouldDraw(2.004, FaceFrameDemand.Active, false));
        Assert.False(pacer.ShouldDraw(2.008, FaceFrameDemand.Active, false));
    }

    [Fact]
    public void ResetDrawsAtOnce()
    {
        var pacer = new FramePacer();
        pacer.ShouldDraw(5, FaceFrameDemand.Active, false);
        pacer.Reset();
        Assert.True(pacer.ShouldDraw(5.001, FaceFrameDemand.Active, false));
    }
}

public class FaceVisualKeyTests
{
    private static FaceVisualKey Key(double time, Vec2 look = default, double blink = 1, Rgba? color = null) =>
        FaceVisualKey.Of(new FaceLayout(new SizeD(114, 32), FaceLibrary.For(Expression.Idle), EyeShape.Rounded,
            1, 1, look, time, 0, 0, false, false), blink, color ?? Rgba.Classic);

    [Fact]
    public void InvisibleBreathingStepIsTheSameFrame() => Assert.Equal(Key(0.92), Key(0.93));

    [Fact]
    public void ABreathIsSeveralFramesButFewerThan10PerSecond()
    {
        var distinct = 0;
        FaceVisualKey? last = null;
        for (var t = 0.0; t < 10; t += 0.1)
        {
            var k = Key(t);
            if (k != last) distinct++;
            last = k;
        }
        Assert.InRange(distinct, 5, 50);
    }

    [Fact]
    public void LookBlinkAndColorChangeTheKey()
    {
        Assert.NotEqual(Key(0), Key(0, new Vec2(0.2, 0)));
        Assert.NotEqual(Key(0), Key(0, blink: 0.5));
        Assert.NotEqual(Key(0), Key(0, color: Rgba.FromArgb(FaceLibrary.Red)));
    }
}

public class IslandTickTests
{
    private static readonly RectD Island = new(860, 0, 200, 34);

    [Fact]
    public void FarAndCollapsedIsSlow() =>
        Assert.Equal(IslandTick.Slow, IslandTick.Interval(IslandMode.Collapsed, new Vec2(100, 900), Island, 1));

    [Fact]
    public void NearOrOpenIsFast()
    {
        Assert.Equal(IslandTick.Fast, IslandTick.Interval(IslandMode.Collapsed, new Vec2(900, 320), Island, 1));
        Assert.Equal(IslandTick.Fast, IslandTick.Interval(IslandMode.Expanded, new Vec2(100, 900), Island, 1));
    }

    [Fact]
    public void DistanceIsInDips()
    {
        var p = new Vec2(960, 500); // 466 px below the pill
        Assert.Equal(IslandTick.Slow, IslandTick.Interval(IslandMode.Collapsed, p, Island, 1));
        Assert.Equal(IslandTick.Fast, IslandTick.Interval(IslandMode.Collapsed, p, Island, 2));
    }
}

public class ClickWatcherTests
{
    [Fact]
    public void ReportsAPressOnce()
    {
        var w = new ClickWatcher();
        Assert.False(w.Update(down: false, pressedSinceLast: false));
        Assert.True(w.Update(down: true, pressedSinceLast: true));
        Assert.False(w.Update(down: true, pressedSinceLast: false));
        Assert.False(w.Update(down: false, pressedSinceLast: false));
        Assert.True(w.Update(down: true, pressedSinceLast: true));
    }

    [Fact]
    public void CatchesAClickBetweenTwoTicks()
    {
        var w = new ClickWatcher();
        w.Update(false, false);
        Assert.True(w.Update(down: false, pressedSinceLast: true));
    }

    [Fact]
    public void AButtonHeldWhenWatchingStartsIsNotAClick()
    {
        var w = new ClickWatcher();
        Assert.False(w.Update(down: true, pressedSinceLast: true));
        Assert.False(w.Update(down: true, pressedSinceLast: false));
    }
}

public class MonitorIdentityTests
{
    private static readonly MonitorGeometry Main = new(@"\\?\DISPLAY#A", new RectD(0, 0, 1920, 1080), 1, true, @"\\.\DISPLAY1");
    private static readonly MonitorGeometry Side = new(@"\\?\DISPLAY#B", new RectD(-2560, 0, 2560, 1440), 1.5, false, @"\\.\DISPLAY2");

    [Fact]
    public void FindsByDevicePath() => Assert.Equal(Side, IslandPlacement.Resolve([Main, Side], Side.Id));

    [Fact]
    public void AValueSavedByV01StillResolves() => Assert.Equal(Side, IslandPlacement.Resolve([Main, Side], @"\\.\DISPLAY2"));

    [Fact]
    public void ThePathWinsOverAnotherMonitorsAlias()
    {
        var odd = Side with { Alias = Main.Id };
        Assert.Equal(Main, IslandPlacement.Resolve([odd, Main], Main.Id));
    }

    [Fact]
    public void UnpluggedFallsBackToPrimary() => Assert.Equal(Main, IslandPlacement.Resolve([Side, Main], @"\\?\DISPLAY#GONE"));
}

public class LogRulesTests
{
    [Fact]
    public void KeepsTheNewestSevenDays()
    {
        var names = Enumerable.Range(1, 10).Select(d => $"deskbot-202612{d:00}.log").Append("notes.txt").Reverse();
        Assert.Equal(["deskbot-20261201.log", "deskbot-20261202.log", "deskbot-20261203.log"], LogRules.Expired(names).Order());
    }

    [Theory]
    [InlineData(@"Could not find file 'C:\Users\Some One\Desktop\secret plan.docx'.", "Could not find file '<path>'.")]
    [InlineData(@"Access to \\server\share\x.txt denied", "Access to <path>")]
    [InlineData(@"   at A.B() in C:\src\App.cs:line 12", "   at A.B() in <path>:line 12")]
    [InlineData("Hotkey 1409 in use", "Hotkey 1409 in use")]
    public void RemovesPaths(string input, string expected) => Assert.Equal(expected, LogRules.Redact(input));

    [Fact]
    public void StopsAtTheSizeCap()
    {
        Assert.True(LogRules.HasRoom(0, 100));
        Assert.True(LogRules.HasRoom(LogRules.MaxFileBytes - 100, 100));
        Assert.False(LogRules.HasRoom(LogRules.MaxFileBytes - 99, 100));
    }
}
