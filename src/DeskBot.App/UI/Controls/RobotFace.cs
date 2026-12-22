using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using DeskBot.Core.Expressions;
using DeskBot.Core.Geometry;
using DeskBot.Core.Settings;

namespace DeskBot.App.UI.Controls;

/// <summary>
/// The robot's face. FaceAnimator (Core) owns the motion and FaceRenderer the drawing;
/// this control only decides when to draw, following the animator's frame demand:
/// a slow timer while the eyes rest, display refreshes capped at 60 fps while they move, nothing while hidden.
/// </summary>
public sealed class RobotFace : FrameworkElement
{
    private readonly FaceAnimator _animator = new();
    private readonly FramePacer _pacer = new();
    private readonly DispatcherTimer _slowTimer = new(DispatcherPriority.Render);
    private readonly DropShadowEffect _glow = new() { ShadowDepth = 0, RenderingBias = RenderingBias.Performance };
    private AppSettings _settings = new();
    private FaceVisualKey? _lastDrawn;
    private FaceFrameDemand? _scheduled; // null = stopped
    private long _lastStep;
    private bool _paused, _powerSaving;

    public RobotFace()
    {
        SnapsToDevicePixels = false;
        _slowTimer.Tick += (_, _) => Advance();
        Loaded += (_, _) => Reschedule();
        Unloaded += (_, _) => Reschedule();
        IsVisibleChanged += (_, _) => Reschedule();
    }

    public void Bind(AppSettings settings)
    {
        _settings.PropertyChanged -= OnSettingsChanged;
        _settings = settings;
        _settings.PropertyChanged += OnSettingsChanged;
        OnSettingsChanged(this, new PropertyChangedEventArgs(null));
    }

    public Expression Expression
    {
        get => _animator.Expression;
        set { _animator.SetExpression(value); Wake(); }
    }

    /// <summary>Loudness of the robot's voice, 0..1.</summary>
    public void SetVoiceLevel(double level) => _animator.SetVoiceLevel(level);

    public bool IsCursorNear => _animator.IsCursorNear;

    /// <summary>Stops all drawing, for example while the Island is tucked or the session is locked.</summary>
    public bool Paused
    {
        get => _paused;
        set { _paused = value; Reschedule(); }
    }

    /// <summary>Windows energy saver: same limits as performance mode, without changing the user's setting.</summary>
    public bool PowerSaving
    {
        get => _powerSaving;
        set { if (value != _powerSaving) { _powerSaving = value; Redraw(); } }
    }

    /// <summary>The cursor in physical pixels; converted here, so mixed-DPI monitors work.</summary>
    public void SetCursorScreen(int x, int y)
    {
        if (FromCenter(x, y) is not { } p) return;
        _animator.SetCursor(p.X, p.Y);
        Wake();
    }

    /// <summary>Looks at a click for a moment.</summary>
    public void Glance(int screenX, int screenY)
    {
        if (FromCenter(screenX, screenY) is not { } p) return;
        _animator.Glance(p.X, p.Y);
        Wake();
    }

    /// <summary>The robot was clicked: the eyes pop.</summary>
    public void Pulse() { _animator.Pulse(); Wake(); }

    /// <summary>Reads settings again after Windows changed one of its own (animation effects).</summary>
    public void RefreshMotion() => OnSettingsChanged(this, new PropertyChangedEventArgs(null));

    private bool PerformanceMode => _settings.PerformanceMode || _powerSaving;

    private FaceStyle CurrentStyle => FaceStyle.Of(_settings, _animator.Settings.ReducedMotion, PerformanceMode);

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        _animator.Settings = new FaceAnimatorSettings
        {
            FollowCursor = _settings.FollowCursor,
            ReducedMotion = MotionPreference.IsReduced(_settings),
            BlinkFrequency = _settings.BlinkFrequency,
            AnimationSpeed = _settings.AnimationSpeed,
            GlitchTheme = _settings.Theme == FaceTheme.Glitch,
            ContinuousTheme = _settings.Theme == FaceTheme.Matrix,
        };
        Redraw();
    }

    private Vec2? FromCenter(int x, int y)
    {
        if (PresentationSource.FromVisual(this) is null) return null;
        var p = PointFromScreen(new Point(x, y));
        return new Vec2(p.X - ActualWidth / 2, p.Y - ActualHeight / 2);
    }

    private void Redraw()
    {
        _lastDrawn = null;
        InvalidateVisual();
        Wake();
    }

    /// <summary>Input arrived: speed up now instead of waiting for the next slow frame.</summary>
    private void Wake()
    {
        if (_scheduled is { } current && _animator.FrameDemand > current) Reschedule();
    }

    private void Reschedule()
    {
        FaceFrameDemand? want = !_paused && IsVisible && IsLoaded ? _animator.FrameDemand : null;
        if (want == _scheduled) return;
        var (wasLive, live) = (_scheduled >= FaceFrameDemand.Gentle, want >= FaceFrameDemand.Gentle);
        if (_scheduled is null) _lastStep = Stopwatch.GetTimestamp(); // hidden time does not count
        _scheduled = want;

        if (live != wasLive)
        {
            _pacer.Reset();
            if (live) CompositionTarget.Rendering += OnRendering;
            else CompositionTarget.Rendering -= OnRendering;
        }
        _slowTimer.Stop();
        if (want is { } demand && !live)
        {
            _slowTimer.Interval = TimeSpan.FromSeconds(demand.Interval(PerformanceMode)!.Value);
            _slowTimer.Start();
        }
    }

    private void OnRendering(object? sender, EventArgs e)
    {
        if (_scheduled is not { } demand || e is not RenderingEventArgs re) return;
        if (_pacer.ShouldDraw(re.RenderingTime.TotalSeconds, demand, PerformanceMode)) Advance();
    }

    private void Advance()
    {
        var now = Stopwatch.GetTimestamp();
        var dt = Stopwatch.GetElapsedTime(_lastStep, now).TotalSeconds;
        _lastStep = now;
        _animator.Step(dt, _scheduled == FaceFrameDemand.Active ? FaceAnimator.MaxFrameDt : FaceAnimator.MaxIdleFrameDt);

        // While resting, only breathing is left; most of those frames would look identical.
        var snapshot = FaceSnapshot.Of(_animator);
        var key = FaceVisualKey.Of(FaceRenderer.Layout(RenderSize, snapshot, CurrentStyle), snapshot.Blink, FaceRenderer.ColorOf(snapshot, CurrentStyle));
        if (_scheduled != FaceFrameDemand.Idle || key != _lastDrawn)
        {
            _lastDrawn = key;
            InvalidateVisual();
        }
        Reschedule();
    }

    protected override void OnRender(DrawingContext dc)
    {
        var snapshot = FaceSnapshot.Of(_animator);
        var style = CurrentStyle;
        Effect? effect = FaceRenderer.UpdateGlow(_glow, snapshot, style) ? _glow : null;
        if (!ReferenceEquals(Effect, effect)) Effect = effect;
        FaceRenderer.Draw(dc, RenderSize, snapshot, style, VisualTreeHelper.GetDpi(this).PixelsPerDip);
    }
}
