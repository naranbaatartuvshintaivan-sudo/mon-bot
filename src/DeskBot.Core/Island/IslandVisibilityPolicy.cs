using DeskBot.Core.Geometry;
using DeskBot.Core.Settings;

namespace DeskBot.Core.Island;

public enum IslandVisibility
{
    AlwaysShow,
    /// <summary>Windows-only: tucks away while a window occupies the Island's place.</summary>
    SmartDodge,
    AutoHide,
}

/// <summary>The foreground window as the policy sees it. Leave it null for the desktop, the shell or DeskBot itself.</summary>
/// <param name="OnIslandMonitor">False when it is on another monitor; it is then ignored.</param>
public readonly record struct ForegroundWindow(RectD Bounds, bool IsMaximized, bool OnIslandMonitor = true);

/// <summary>
/// Decides whether the collapsed Island is tucked up into a thin strip.
/// AutoHide is a port of AutoHideTracker (IslandMode.swift). SmartDodge reuses its zones and delay.
/// All rectangles and the cursor must use the same unit; pass that unit's size of one DIP as <c>scale</c>.
/// </summary>
public sealed class IslandVisibilityPolicy
{
    public static readonly TimeSpan Delay = TimeSpan.FromSeconds(2.5);
    /// <summary>SmartDodge only: how long the cursor must rest at the edge, so reaching for a browser tab does not reveal the Island.</summary>
    public static readonly TimeSpan RevealDwell = TimeSpan.FromMilliseconds(150);
    /// <summary>Visible height of the strip.</summary>
    public const double Peek = 4;
    public const double SideMargin = 40;
    public const double EdgeMargin = 8;

    private DateTimeOffset? _lastNear;
    private DateTimeOffset? _dwellStart;

    public bool IsTucked { get; private set; }

    public static IslandVisibility ModeOf(AppSettings s) =>
        s.AutoHide ? IslandVisibility.AutoHide
        : s.SmartDodge ? IslandVisibility.SmartDodge
        : IslandVisibility.AlwaysShow;

    /// <param name="island">The pill where it sits when it is not tucked.</param>
    /// <returns>True when <see cref="IsTucked"/> changed.</returns>
    public bool Update(DateTimeOffset now, IslandVisibility visibility, IslandMode mode, bool pinned,
        Vec2 cursor, RectD island, ForegroundWindow? foreground = null, double scale = 1)
    {
        var before = IsTucked;
        var dodging = visibility == IslandVisibility.SmartDodge;

        if (visibility == IslandVisibility.AlwaysShow || mode != IslandMode.Collapsed || (dodging && pinned))
        {
            Show(now);
        }
        else if (dodging && !IsObstructed(island, foreground))
        {
            IsTucked = false;
            _dwellStart = null;
            _lastNear = null; // the next obstruction tucks at once
        }
        else if (IsNear(cursor, island, IsTucked, scale))
        {
            if (!IsTucked || !dodging) Show(now);
            else if (now - (_dwellStart ??= now) >= RevealDwell) Show(now);
        }
        else
        {
            _dwellStart = null;
            if (!dodging) _lastNear ??= now;
            if (_lastNear is not { } near || now - near > Delay) IsTucked = true;
        }
        return before != IsTucked;
    }

    private void Show(DateTimeOffset now)
    {
        IsTucked = false;
        _lastNear = now;
        _dwellStart = null;
    }

    private static bool IsObstructed(RectD island, ForegroundWindow? foreground) =>
        foreground is { OnIslandMonitor: true } w && (w.IsMaximized || w.Bounds.Overlaps(island));

    private static bool IsNear(Vec2 p, RectD island, bool tucked, double scale)
    {
        var visible = tucked ? island with { Height = Peek * scale } : island;
        return visible.Contains(p, 2 * scale)
            || (Math.Abs(p.X - island.MidX) < island.Width / 2 + SideMargin * scale
                && p.Y <= island.Y + EdgeMargin * scale);
    }
}
