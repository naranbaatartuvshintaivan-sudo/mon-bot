using DeskBot.Core.Geometry;

namespace DeskBot.Core.Island;

/// <summary>One monitor. Bounds are physical pixels in virtual-screen coordinates; X and Y can be negative.</summary>
/// <param name="Id">Stable identity used to remember the user's choice.</param>
/// <param name="Scale">1.0 = 100 %, 1.5 = 150 %.</param>
/// <param name="Alias">Another id that older settings may hold for this monitor.</param>
public sealed record MonitorGeometry(string Id, RectD Bounds, double Scale, bool IsPrimary = false, string? Alias = null);

/// <summary>Transparent space around the pill inside its window, in DIPs (glow and overshoot).</summary>
public readonly record struct IslandPadding(double Side, double Bottom);

/// <param name="Window">Physical pixel rectangle for SetWindowPos (whole numbers).</param>
/// <param name="Island">Physical pixel rectangle of the visible pill.</param>
public readonly record struct IslandPlacementResult(RectD Window, RectD Island);

/// <summary>Port of IslandLayout.place and IslandSnap for screens without a notch, plus per-monitor DPI.</summary>
public static class IslandPlacement
{
    public const double CenterSnap = 18;
    public const double TopSnap = 14;

    /// <summary>The remembered monitor, or the primary one when it is unplugged.</summary>
    public static MonitorGeometry? Resolve(IReadOnlyList<MonitorGeometry> monitors, string? id) =>
        (string.IsNullOrEmpty(id) ? null : monitors.FirstOrDefault(m => m.Id == id)
            ?? monitors.FirstOrDefault(m => m.Alias == id))
        ?? monitors.FirstOrDefault(m => m.IsPrimary)
        ?? monitors.FirstOrDefault();

    /// <summary>Places the pill at the top center plus the user's offsets, and never outside the monitor.</summary>
    public static IslandPlacementResult Place(MonitorGeometry monitor, SizeD sizeDip,
        double offsetXDip = 0, double topOffsetDip = 0, IslandPadding padding = default)
    {
        var (b, sc) = (monitor.Bounds, monitor.Scale);
        var width = Math.Min(Math.Round(sizeDip.Width * sc), b.Width);
        var height = Math.Min(Math.Round(sizeDip.Height * sc), b.Height);
        var x = Math.Clamp(Math.Round(b.MidX - width / 2 + offsetXDip * sc), b.X, b.Right - width);
        var y = Math.Clamp(Math.Round(b.Y + topOffsetDip * sc), b.Y, b.Bottom - height);

        var side = Math.Ceiling(padding.Side * sc);
        var bottom = Math.Ceiling(padding.Bottom * sc);
        return new IslandPlacementResult(
            new RectD(x - side, y, width + 2 * side, height + bottom),
            new RectD(x, y, width, height));
    }

    /// <summary>Turns the end of a drag into the offsets to save, in whole DIPs, with magnetic snapping.</summary>
    /// <param name="topCenterPx">Top center of the pill in physical pixels.</param>
    public static (double OffsetX, double TopOffset) Snap(MonitorGeometry monitor, Vec2 topCenterPx)
    {
        var offsetX = (topCenterPx.X - monitor.Bounds.MidX) / monitor.Scale;
        var top = (topCenterPx.Y - monitor.Bounds.Y) / monitor.Scale;
        if (Math.Abs(offsetX) < CenterSnap) offsetX = 0;
        if (top < TopSnap) top = 0;
        return (Math.Round(offsetX, MidpointRounding.AwayFromZero), Math.Round(top, MidpointRounding.AwayFromZero));
    }
}
