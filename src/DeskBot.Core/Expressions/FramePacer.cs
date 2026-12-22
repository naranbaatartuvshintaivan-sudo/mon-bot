namespace DeskBot.Core.Expressions;

/// <summary>
/// Drops display refreshes so the face draws at the rate it needs and never above 60 fps.
/// Keeps a schedule instead of measuring from the last frame, so a 75 Hz display still averages 60.
/// </summary>
public sealed class FramePacer
{
    public const double MinInterval = 1.0 / 60;
    private const double Tolerance = 0.001;

    private double? _due;

    public bool ShouldDraw(double now, FaceFrameDemand demand, bool performanceMode)
    {
        if (_due is { } due && now + Tolerance < due) return false;
        var interval = Math.Max(MinInterval, demand.Interval(performanceMode) ?? 0);
        var next = (_due ?? now) + interval;
        _due = next + Tolerance < now ? now + interval : next; // after a stall, start a new schedule
        return true;
    }

    public void Reset() => _due = null;
}

/// <summary>What the eyes look like, rounded to 0.2 DIP. An idle frame with the same key does not need drawing.</summary>
public readonly record struct FaceVisualKey(
    (int X, int Y, int W, int H) Left, (int X, int Y, int W, int H) Right, Rgba Color)
{
    public static FaceVisualKey Of(FaceLayout layout, double blinkOpenness, Rgba color)
    {
        return new FaceVisualKey(Eye(layout.Left), Eye(layout.Right), color);

        (int, int, int, int) Eye(EyePlacement e) => (Q(e.Center.X), Q(e.Center.Y), Q(e.Width), Q(e.Height * blinkOpenness));
        static int Q(double v) => (int)Math.Round(v * 5);
    }
}
