using DeskBot.Core.Geometry;
using DeskBot.Core.Settings;

namespace DeskBot.Core.Island;

public enum IslandMode
{
    Collapsed,
    Hover,
    Alert,
    Expanded,
    /// <summary>A voice session: what the robot hears, says or does. Ends only through <see cref="IslandModeMachine.FinishVoice"/>.</summary>
    Voice,
}

/// <summary>Island size for each mode, in DIPs. Port of IslandSizing (IslandMode.swift) without the notch.</summary>
public readonly record struct IslandSizing(
    double IslandWidth = 190, double IslandHeight = 34, double HoverWidth = 360,
    double PanelWidth = 640, double PanelHeight = 420)
{
    public const double AlertBarHeight = 58;
    public const double MinAlertWidth = 400;
    public const double VoiceWidth = 440;
    public const double VoiceBarHeight = 64;

    public static IslandSizing From(AppSettings s) =>
        new(s.IslandWidth, s.IslandHeight, s.HoverWidth, s.PanelWidth, s.PanelHeight);

    public double HeaderHeight(IslandMode mode) => mode == IslandMode.Collapsed ? IslandHeight : IslandHeight + 8;

    public double FaceWidth(IslandMode mode) =>
        mode == IslandMode.Collapsed ? Math.Clamp(IslandWidth * 0.6, 80, 160) : 124;

    public SizeD Size(IslandMode mode) => mode switch
    {
        IslandMode.Collapsed => new(IslandWidth, HeaderHeight(mode)),
        IslandMode.Hover => new(HoverWidth, HeaderHeight(mode)),
        IslandMode.Alert => new(Math.Max(HoverWidth, MinAlertWidth), HeaderHeight(mode) + AlertBarHeight),
        IslandMode.Voice => new(Math.Max(HoverWidth, VoiceWidth), HeaderHeight(mode) + VoiceBarHeight),
        _ => new(PanelWidth, PanelHeight),
    };
}

/// <summary>
/// Hover delay, auto-collapse, clicks, Esc, pin and alert. Port of IslandModeMachine (IslandMode.swift).
/// Methods that can change the mode return the new mode, or null when nothing changed.
/// </summary>
public sealed class IslandModeMachine
{
    public static readonly TimeSpan MinExpandedCollapse = TimeSpan.FromSeconds(0.9);

    private DateTimeOffset? _hoverAt;
    private DateTimeOffset? _collapseAt;

    public IslandMode Mode { get; private set; } = IslandMode.Collapsed;
    public bool IsPointerInside { get; private set; }

    public void Pointer(bool inside, DateTimeOffset now, TimeSpan hoverDelay, TimeSpan autoCollapse)
    {
        if (inside == IsPointerInside) return;
        IsPointerInside = inside;
        if (inside)
        {
            _collapseAt = null;
            if (Mode == IslandMode.Collapsed) _hoverAt = now + hoverDelay;
            return;
        }
        _hoverAt = null;
        if (Mode == IslandMode.Hover) _collapseAt = now + autoCollapse;
        else if (Mode == IslandMode.Expanded)
            _collapseAt = now + (autoCollapse > MinExpandedCollapse ? autoCollapse : MinExpandedCollapse);
    }

    public IslandMode? Tick(DateTimeOffset now, bool pinned, bool textFocused = false)
    {
        if (_hoverAt is { } h && now >= h)
        {
            _hoverAt = null;
            if (Mode == IslandMode.Collapsed && IsPointerInside) return Set(IslandMode.Hover);
        }
        if (_collapseAt is { } c && now >= c)
        {
            _collapseAt = null;
            if (IsPointerInside) return null;
            if (Mode == IslandMode.Expanded && (pinned || textFocused)) return null;
            if (Mode is IslandMode.Hover or IslandMode.Expanded) return Set(IslandMode.Collapsed);
        }
        return null; // an alert stays until Done or Snooze
    }

    /// <summary>A click on the robot.</summary>
    public IslandMode Click()
    {
        Set(Mode == IslandMode.Expanded ? IslandMode.Collapsed : IslandMode.Expanded);
        return Mode;
    }

    /// <summary>Closes the panel even when it is pinned.</summary>
    public IslandMode? Escape() => Mode == IslandMode.Expanded ? Set(IslandMode.Collapsed) : null;

    /// <summary>A click outside, or the panel lost focus.</summary>
    public IslandMode? OutsideClick(bool pinned) =>
        Mode == IslandMode.Expanded && !pinned ? Set(IslandMode.Collapsed) : null;

    public void ShowAlert() => Set(IslandMode.Alert);

    public void FinishAlert()
    {
        if (Mode == IslandMode.Alert) Set(IsPointerInside ? IslandMode.Hover : IslandMode.Collapsed);
    }

    public void StartVoice() => Set(IslandMode.Voice);

    public void FinishVoice()
    {
        if (Mode == IslandMode.Voice) Set(IsPointerInside ? IslandMode.Hover : IslandMode.Collapsed);
    }

    public IslandMode? Set(IslandMode mode)
    {
        if (mode == Mode) return null;
        Mode = mode;
        _hoverAt = null;
        _collapseAt = null;
        return mode;
    }
}

/// <summary>Port of IslandEasing: the exact WPF BackEase and CubicEase (EaseOut) formulas.</summary>
public static class IslandEasing
{
    public const double GrowSeconds = 0.36;
    public const double ShrinkSeconds = 0.24;
    public const double SlideSeconds = 0.26;
    public const double BackAmplitude = 0.22;

    public static double BackOut(double t, double amplitude = BackAmplitude)
    {
        var u = 1 - Math.Clamp(t, 0, 1);
        return 1 - (u * u * u - u * amplitude * Math.Sin(Math.PI * u));
    }

    public static double CubicOut(double t)
    {
        var u = 1 - Math.Clamp(t, 0, 1);
        return 1 - u * u * u;
    }
}
