using DeskBot.Core.Geometry;

namespace DeskBot.Core.Expressions;

public sealed record FaceAnimatorSettings
{
    public bool FollowCursor { get; init; } = true;
    public bool ReducedMotion { get; init; }
    public double BlinkFrequency { get; init; } = 1;
    public double AnimationSpeed { get; init; } = 1;
    /// <summary>Schedules the RGB-split bursts of the Glitch theme.</summary>
    public bool GlitchTheme { get; init; }
    /// <summary>The theme never stands still (Matrix rain), so it needs at least 30 fps.</summary>
    public bool ContinuousTheme { get; init; }
}

/// <summary>How often the face must be redrawn. Ordered from cheapest to most expensive.</summary>
public enum FaceFrameDemand
{
    /// <summary>Only breathing is left: 10 Hz.</summary>
    Idle,
    /// <summary>A slow overlay (zzz, ♪): 20 Hz.</summary>
    Ambient,
    /// <summary>The robot looks around by itself: 30 Hz.</summary>
    Gentle,
    /// <summary>Transition, blink, cursor tracking, fast overlay: the display's refresh rate.</summary>
    Active,
}

public static class FaceFrameDemandExtensions
{
    /// <summary>Seconds between frames. Null means every display refresh.</summary>
    public static double? Interval(this FaceFrameDemand demand, bool performanceMode) => demand switch
    {
        FaceFrameDemand.Idle => 1.0 / 10,
        FaceFrameDemand.Ambient => 1.0 / 20,
        FaceFrameDemand.Gentle => 1.0 / 30,
        _ => performanceMode ? 1.0 / 30 : null,
    };
}

/// <summary>
/// Port of FaceAnimator.swift: all face motion, without rendering.
/// Coordinates are DIPs measured from the center of the face, Y down.
/// </summary>
public sealed class FaceAnimator
{
    public const double TransitionSeconds = 0.24;
    public const double MaxFrameDt = 0.05;
    public const double LookRate = 7.5;
    public const double ReducedLookRate = 14;
    public const double ReducedLookScale = 0.6;
    public const double LookRange = 420;
    public const double NoticeRadius = 170;
    public const double NoticeRate = 6;
    public const double CursorFreshSeconds = 8;
    public const double ClickPulseDecay = 2.8;
    /// <summary>Normalized distance below which the eyes count as settled.</summary>
    public const double LookSettle = 0.02;
    public const double NoticeSettle = 0.005;
    /// <summary>Larger dt clamp for low frame rates, so time does not slow down at 10 Hz.</summary>
    public const double MaxIdleFrameDt = 0.15;
    public const FaceOverlay SlowOverlays = FaceOverlay.Zzz | FaceOverlay.Notes;

    private readonly Func<double> _random;
    private double _lastCursorMove = -100;
    private Vec2? _glanceTarget;
    private double _glanceUntil;
    private Vec2 _idleLook;
    private double _idleLookUntil;
    private double _nextIdleAction = 6;
    private double _glitchUntil;
    private double _nextGlitch = 3;

    public FaceAnimator(FaceAnimatorSettings? settings = null, Func<double>? random = null)
    {
        Settings = settings ?? new FaceAnimatorSettings();
        _random = random ?? Random.Shared.NextDouble;
    }

    public FaceAnimatorSettings Settings { get; set; }

    public Expression Expression { get; private set; } = Expression.Idle;
    public FaceParameters From { get; private set; } = FaceLibrary.For(Expression.Idle);
    public FaceParameters To { get; private set; } = FaceLibrary.For(Expression.Idle);
    public double TransitionProgress { get; private set; } = 1;
    public Vec2? Cursor { get; private set; }
    public Vec2 Look { get; private set; }
    public double Time { get; private set; }
    public BlinkScheduler Blink { get; } = new();
    public double Notice { get; private set; }
    public double ClickPulse { get; private set; }

    public double EasedProgress => EyeMath.EaseOutCubic(TransitionProgress);
    public FaceParameters CurrentParameters => FaceParameters.Lerp(From, To, EasedProgress);
    public bool IsGlitching => Settings.GlitchTheme && Time < _glitchUntil;
    public bool IsCursorNear => Cursor is { } c && c.Length < NoticeRadius;

    public void SetExpression(Expression value)
    {
        if (value == Expression) return;
        From = CurrentParameters; // start from what is on screen, so nothing jumps
        To = FaceLibrary.For(value);
        Expression = value;
        TransitionProgress = 0;
    }

    /// <summary>Loudness of the robot's voice, 0..1. Only visible while it is speaking.</summary>
    public void SetVoiceLevel(double level)
    {
        if (Expression == Expression.Speaking) To = FaceLibrary.Speaking(Math.Clamp(level, 0, 1));
    }

    public void SetCursor(double dx, double dy)
    {
        var p = new Vec2(dx, dy);
        if (Cursor is { } old && (old - p).Length < 0.5) return;
        Cursor = p;
        _lastCursorMove = Time;
    }

    /// <summary>Looks toward a click for a moment.</summary>
    public void Glance(double dx, double dy, double seconds = 0.7)
    {
        _glanceTarget = new Vec2(dx, dy);
        _glanceUntil = Time + seconds;
    }

    public void Pulse() => ClickPulse = 1;

    /// <param name="rawDt">Seconds since the previous frame.</param>
    /// <param name="maxDt">Pass <see cref="MaxIdleFrameDt"/> when drawing at a reduced rate.</param>
    public void Step(double rawDt, double maxDt = MaxFrameDt)
    {
        if (rawDt <= 0) return;
        var dt = Math.Min(rawDt, maxDt) * Settings.AnimationSpeed;
        Time += dt;
        Update(dt);
    }

    private void Update(double dt)
    {
        var reduced = Settings.ReducedMotion;
        TransitionProgress = Math.Min(1, TransitionProgress + dt / TransitionSeconds * (reduced ? 2 : 1));

        var canBlink = BlinkScheduler.CanBlink(Expression);
        Blink.Update(Time, canBlink, Expression == Expression.Sleepy, Settings.BlinkFrequency, _random);

        if (IsWandering && Time >= _nextIdleAction)
        {
            var x = (_random() * 2 - 1) * 0.75;
            var y = (_random() * 2 - 1) * 0.4;
            _idleLook = new Vec2(x, y);
            _idleLookUntil = Time + 1.0 + _random() * 1.2;
            _nextIdleAction = Time + 4 + _random() * 8;
            if (_random() < 0.35) Blink.PullForward(Time + 0.3);
        }
        Look = EyeMath.SmoothToward(Look, LookTarget, dt, reduced ? ReducedLookRate : LookRate);

        var before = Notice;
        Notice += ((IsCursorNear ? 1 : 0) - Notice) * EyeMath.SmoothFactor(dt, NoticeRate);
        if (before < 0.5 && Notice >= 0.5 && !Blink.IsBlinking && canBlink) Blink.Trigger(Time);

        ClickPulse = Math.Max(0, ClickPulse - dt * ClickPulseDecay);

        if (Settings.GlitchTheme && !reduced && Time >= _nextGlitch)
        {
            _glitchUntil = Time + 0.14 + _random() * 0.14;
            _nextGlitch = Time + 2 + _random() * 4;
        }
    }

    private bool IsWandering =>
        !Settings.FollowCursor || Cursor is null || Time - _lastCursorMove >= CursorFreshSeconds;

    private bool IsGlancing => _glanceTarget is not null && Time < _glanceUntil;

    /// <summary>Where the eyes should point now, reduced-motion scale included.</summary>
    public Vec2 LookTarget
    {
        get
        {
            var target = Vec2.Zero;
            if (Settings.FollowCursor && Cursor is { } c) target = LookAt(c);
            if (IsWandering && Time < _idleLookUntil) target = _idleLook;
            if (Expression == Expression.NewMessage) target = new Vec2(0.85, -0.6);
            else if (Expression == Expression.Sleepy) target = new Vec2(0, 0.35);
            if (IsGlancing) target = LookAt(_glanceTarget!.Value);
            return Settings.ReducedMotion ? target * ReducedLookScale : target;
        }
    }

    public FaceFrameDemand FrameDemand
    {
        get
        {
            if (TransitionProgress < 1 || Blink.IsBlinking || ClickPulse > 0 || IsGlitching) return FaceFrameDemand.Active;
            if (Math.Abs(Notice - (IsCursorNear ? 1 : 0)) > NoticeSettle) return FaceFrameDemand.Active;

            // Wake up early, so an event is not missed between two idle frames.
            const double soon = MaxIdleFrameDt;
            if (BlinkScheduler.CanBlink(Expression) && Blink.NextBlink - Time < soon) return FaceFrameDemand.Active;
            if (Settings.GlitchTheme && !Settings.ReducedMotion && _nextGlitch - Time < soon) return FaceFrameDemand.Active;
            if (To.Bounce > 0.001 && !Settings.ReducedMotion) return FaceFrameDemand.Active;
            if ((To.Overlay & ~SlowOverlays) != 0) return FaceFrameDemand.Active;

            var demand = To.Overlay == FaceOverlay.None ? FaceFrameDemand.Idle : FaceFrameDemand.Ambient;
            if (Settings.ContinuousTheme) demand = FaceFrameDemand.Gentle;
            if ((Look - LookTarget).Length > LookSettle)
                demand = Max(demand, IsSelfDrivenLook ? FaceFrameDemand.Gentle : FaceFrameDemand.Active);
            if (IsWandering && _nextIdleAction - Time < soon) demand = Max(demand, FaceFrameDemand.Gentle);
            return demand;
        }
    }

    /// <summary>The eyes move because the robot wanders, not because of the user or an expression.</summary>
    private bool IsSelfDrivenLook =>
        IsWandering && !IsGlancing && Expression is not (Expression.NewMessage or Expression.Sleepy);

    private static FaceFrameDemand Max(FaceFrameDemand a, FaceFrameDemand b) => a > b ? a : b;

    private static Vec2 LookAt(Vec2 p)
    {
        var (x, y) = EyeMath.LookVector(p.X, p.Y, LookRange);
        return new Vec2(x, y);
    }
}
