using DeskBot.Core.Geometry;

namespace DeskBot.Core.Expressions;

public readonly record struct EyeShapeMetrics(double Aspect, double Roundness)
{
    public static EyeShapeMetrics Of(EyeShape shape) => shape switch
    {
        EyeShape.Pill => new(0.58, 0.5),
        EyeShape.Circle => new(1.0, 0.5),
        EyeShape.Square => new(0.92, 0.16),
        _ => new(0.8, 0.36),
    };
}

/// <summary>Center and size of one eye, before the blink is applied. Side is -1 (left) or +1 (right).</summary>
public readonly record struct EyePlacement(int Side, Vec2 Center, double Width, double Height);

/// <summary>Port of FaceLayout.swift. Local face coordinates, origin top-left.</summary>
public sealed record FaceLayout
{
    public FaceLayout(SizeD size, in FaceParameters p, EyeShape shape, double eyeSize, double eyeSpacing,
        Vec2 look, double time, double notice, double clickPulse, bool reducedMotion, bool performanceMode)
    {
        var h = size.Height;
        Size = size;
        BaseHeight = Math.Min(h * 0.62 * eyeSize, h * 0.92);
        BaseWidth = BaseHeight * EyeShapeMetrics.Of(shape).Aspect;
        Spacing = Math.Max(BaseWidth * 1.95 * eyeSpacing, BaseWidth * 1.2);

        var breathe = reducedMotion || performanceMode ? 1 : 1 + 0.022 * Math.Sin(time * 1.7);
        var bounce = reducedMotion ? 0 : -p.Bounce * h * Math.Abs(Math.Sin(time * p.BounceSpeed * 0.5));
        var scale = breathe * (1 + 0.08 * notice + 0.22 * clickPulse);
        Center = new Vec2(
            size.Width / 2 + look.X * BaseWidth * 0.6,
            h / 2 + p.OffsetY * h + bounce + look.Y * BaseHeight * 0.28);

        Left = new EyePlacement(-1, Center - new Vec2(Spacing / 2, 0),
            BaseWidth * p.EyeWidth * scale, BaseHeight * p.EyeHeight * scale);
        Right = new EyePlacement(1, Center + new Vec2(Spacing / 2, p.RightEyeLift * h),
            BaseWidth * p.EyeWidth * scale * p.RightEyeScale, BaseHeight * p.EyeHeight * scale * p.RightEyeScale);
    }

    public SizeD Size { get; }
    public double BaseWidth { get; }
    public double BaseHeight { get; }
    public double Spacing { get; }
    /// <summary>Midpoint between the eyes, with look, bounce and offset applied.</summary>
    public Vec2 Center { get; }
    public EyePlacement Left { get; }
    public EyePlacement Right { get; }

    public double OverlayRight => Math.Min(Size.Width / 2 + Spacing / 2 + BaseWidth * 1.05, Size.Width - BaseHeight * 0.35);
    public double OverlayLeft => Math.Max(Size.Width / 2 - Spacing / 2 - BaseWidth * 1.05, BaseHeight * 0.35);
}

/// <summary>
/// One eye = rounded rectangle, minus a tilted lid, minus an ellipse from below.
/// Holds the numbers the renderer needs and answers hit tests, so the shape is testable without WPF.
/// </summary>
public sealed record EyeGeometry
{
    /// <param name="height">Height with the blink applied.</param>
    /// <param name="lidAngle">Degrees. Positive lowers the inner side (angry); mirrored for the right eye.</param>
    public EyeGeometry(Vec2 center, double width, double height, double cornerRadius,
        double lidTop, double lidAngle, double bottomCut, int side)
    {
        Bounds = new RectD(center.X - width / 2, center.Y - height / 2, width, height);
        CornerRadius = Math.Max(0, Math.Min(cornerRadius, Math.Min(width, height) / 2));
        if (lidTop > 0.001)
        {
            LidPivot = new Vec2(center.X, Bounds.Y + lidTop * height);
            LidAngleDegrees = lidAngle * -side;
        }
        if (bottomCut > 0.001)
        {
            CutRadius = new Vec2(width * 0.78, height * 0.95);
            CutCenter = new Vec2(center.X, Bounds.Bottom + CutRadius.Y - bottomCut * height * 1.25);
        }
    }

    public RectD Bounds { get; }
    public double CornerRadius { get; }
    /// <summary>The lid's lower edge passes through this point. Null when the eye has no lid.</summary>
    public Vec2? LidPivot { get; }
    /// <summary>Clockwise on screen, ready for a WPF RotateTransform.</summary>
    public double LidAngleDegrees { get; }
    public Vec2? CutCenter { get; }
    public Vec2 CutRadius { get; }

    public bool Contains(Vec2 p)
    {
        if (!InRoundedRect(p)) return false;
        if (LidPivot is { } pivot)
        {
            // Undo the lid's rotation; everything above the edge is covered.
            var a = LidAngleDegrees * Math.PI / 180;
            var d = p - pivot;
            if (-d.X * Math.Sin(a) + d.Y * Math.Cos(a) < 0) return false;
        }
        if (CutCenter is { } c)
        {
            var dx = (p.X - c.X) / CutRadius.X;
            var dy = (p.Y - c.Y) / CutRadius.Y;
            if (dx * dx + dy * dy <= 1) return false;
        }
        return true;
    }

    private bool InRoundedRect(Vec2 p)
    {
        if (!Bounds.Contains(p)) return false;
        var r = CornerRadius;
        var dx = Math.Max(0, Math.Max(Bounds.X + r - p.X, p.X - (Bounds.Right - r)));
        var dy = Math.Max(0, Math.Max(Bounds.Y + r - p.Y, p.Y - (Bounds.Bottom - r)));
        return dx * dx + dy * dy <= r * r;
    }
}
