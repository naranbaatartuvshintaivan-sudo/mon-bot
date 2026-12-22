using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using DeskBot.Core.Expressions;
using DeskBot.Core.Geometry;
using DeskBot.Core.Settings;

namespace DeskBot.App.UI.Controls;

/// <summary>One moment of the animator: everything needed to draw a frame.</summary>
internal readonly record struct FaceSnapshot(FaceParameters From, FaceParameters To, double Progress, FaceParameters Current,
    Vec2 Look, double Blink, double Notice, double ClickPulse, double Time, bool Glitching)
{
    public static FaceSnapshot Of(FaceAnimator a) => new(a.From, a.To, a.EasedProgress, a.CurrentParameters,
        a.Look, a.Blink.Openness, a.Notice, a.ClickPulse, a.Time, a.IsGlitching);
}

/// <summary>The user's settings that change how a frame looks.</summary>
internal readonly record struct FaceStyle(FaceTheme Theme, EyeShape Shape, double EyeSize, double EyeSpacing,
    double Glow, string CustomColor, bool ReducedMotion, bool PerformanceMode)
{
    public static FaceStyle Of(AppSettings s, bool reducedMotion, bool performanceMode) =>
        new(s.Theme, s.EyeShape, s.EyeSize, s.EyeSpacing, s.GlowIntensity, s.CustomColor, reducedMotion, performanceMode);
}

/// <summary>
/// Port of FaceRenderer.swift. Draws the face from geometry, never from images.
/// The glow is a WPF effect that the caller puts on the visual.
/// </summary>
internal static class FaceRenderer
{
    private static readonly Rgba Ink = new(0x05, 0x06, 0x08);
    private static readonly Typeface GlyphFace = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);

    public static FaceLayout Layout(Size size, in FaceSnapshot s, in FaceStyle style) =>
        new(new SizeD(size.Width, size.Height), s.Current, style.Shape, style.EyeSize, style.EyeSpacing,
            s.Look, s.Time, s.Notice, s.ClickPulse, style.ReducedMotion, style.PerformanceMode);

    public static Rgba ColorOf(in FaceSnapshot s, in FaceStyle style) =>
        FacePalette.Current(s.From, s.To, s.Progress, s.Current.Brightness, style.Theme, s.Time, style.CustomColor);

    /// <summary>Updates the glow and returns false when there should be none.</summary>
    public static bool UpdateGlow(DropShadowEffect glow, in FaceSnapshot s, in FaceStyle style)
    {
        if (style.PerformanceMode || style.Glow <= 0.01) return false;
        var color = ToColor(ColorOf(s, style));
        var blur = 4 + 16 * style.Glow * s.Current.Glow * (1 + 0.3 * s.Notice);
        var opacity = Math.Clamp(0.4 + 0.55 * style.Glow, 0, 1);
        if (glow.Color != color) glow.Color = color;
        if (Math.Abs(glow.BlurRadius - blur) > 0.2) glow.BlurRadius = blur;
        if (Math.Abs(glow.Opacity - opacity) > 0.01) glow.Opacity = opacity;
        return true;
    }

    public static void Draw(DrawingContext dc, Size size, in FaceSnapshot s, in FaceStyle style, double pixelsPerDip)
    {
        if (size.Width < 4 || size.Height < 4) return;
        var layout = Layout(size, s, style);
        var color = ColorOf(s, style);
        var fill = BuildFill(color, s, style);
        DrawEye(dc, layout.Left, s, style, color, fill);
        DrawEye(dc, layout.Right, s, style, color, fill);
        DrawOverlays(dc, layout, s.Current.Overlay, color, s.Time, pixelsPerDip);
    }

    public static Color ToColor(Rgba c) => Color.FromArgb(c.A, c.R, c.G, c.B);

    private static Brush BuildFill(Rgba color, in FaceSnapshot s, in FaceStyle style)
    {
        if (style.Theme == FaceTheme.Aurora && s.From.SemanticColor is null && s.To.SemanticColor is null)
        {
            var a = Rgba.Brighten(FacePalette.ThemeColor(FaceTheme.Aurora, s.Time, null), s.Current.Brightness);
            var b = Rgba.Brighten(FacePalette.ThemeColor(FaceTheme.Aurora, s.Time, null, secondary: true), s.Current.Brightness);
            var brush = new LinearGradientBrush(ToColor(a), ToColor(b), new Point(0, 0), new Point(1, 1));
            brush.Freeze();
            return brush;
        }
        return Frozen(style.Theme == FaceTheme.Matrix && s.Current.SemanticColor is null ? color with { A = 0xB0 } : color);
    }

    private static void DrawEye(DrawingContext dc, EyePlacement eye, in FaceSnapshot s, in FaceStyle style, Rgba color, Brush fill)
    {
        var p = s.Current;
        double x = eye.Center.X, y = eye.Center.Y, w = eye.Width, h = eye.Height;
        if (p.Overlay.HasFlag(FaceOverlay.Ring)) { DrawRingEye(dc, x, y, Math.Max(w, h), color, eye.Side, s.Time); return; }
        if (p.Overlay.HasFlag(FaceOverlay.Wave)) { DrawWaveEye(dc, x, y, w, h, fill, eye.Side, s.Time); return; }
        if (p.Overlay.HasFlag(FaceOverlay.PixelX)) { DrawPixelX(dc, x, y, Math.Min(w, h) * 1.1, color, s.Time); return; }

        var open = h * Math.Max(0.07, s.Blink);
        var shape = BuildEye(new EyeGeometry(eye.Center, w, open, Math.Min(w, open) * EyeShapeMetrics.Of(style.Shape).Roundness,
            p.LidTop, p.LidAngle, p.BottomCut, eye.Side));

        if (s.Glitching)
        {
            var jitter = (Random.Shared.NextDouble() - 0.5) * 4;
            dc.PushTransform(new TranslateTransform(-2.5 + jitter, 0));
            dc.DrawGeometry(Frozen(new Rgba(0xFF, 0x30, 0x60, 0x90)), null, shape);
            dc.Pop();
            dc.PushTransform(new TranslateTransform(2.5 + jitter, 0));
            dc.DrawGeometry(Frozen(new Rgba(0x30, 0xF0, 0xFF, 0x90)), null, shape);
            dc.Pop();
        }
        dc.DrawGeometry(fill, null, shape);
        if (style.Theme == FaceTheme.Matrix && !style.PerformanceMode && p.SemanticColor is null)
            DrawMatrixRain(dc, shape, x, y, w, open, eye.Side, s.Time);
    }

    private static Geometry BuildEye(EyeGeometry eye)
    {
        var b = eye.Bounds;
        Geometry shape = new RectangleGeometry(new Rect(b.X, b.Y, b.Width, b.Height), eye.CornerRadius, eye.CornerRadius);
        if (eye.LidPivot is { } pivot)
        {
            var lid = new RectangleGeometry(new Rect(pivot.X - b.Width * 1.5, pivot.Y - b.Height * 2, b.Width * 3, b.Height * 2))
            {
                Transform = new RotateTransform(eye.LidAngleDegrees, pivot.X, pivot.Y),
            };
            shape = new CombinedGeometry(GeometryCombineMode.Exclude, shape, lid);
        }
        if (eye.CutCenter is { } cut)
            shape = new CombinedGeometry(GeometryCombineMode.Exclude, shape,
                new EllipseGeometry(new Point(cut.X, cut.Y), eye.CutRadius.X, eye.CutRadius.Y));
        shape.Freeze();
        return shape;
    }

    private static void DrawRingEye(DrawingContext dc, double x, double y, double d, Rgba col, int side, double time)
    {
        var r = d * 0.4;
        var track = new Pen(Frozen(col with { A = 0x40 }), d * 0.12);
        dc.DrawEllipse(null, track, new Point(x, y), r, r);

        var a0 = time * 5.5 * side;
        var a1 = a0 + Math.PI * 0.62;
        var sg = new StreamGeometry();
        using (var ctx = sg.Open())
        {
            ctx.BeginFigure(new Point(x + r * Math.Cos(a0), y + r * Math.Sin(a0)), false, false);
            ctx.ArcTo(new Point(x + r * Math.Cos(a1), y + r * Math.Sin(a1)), new Size(r, r), 0, false, SweepDirection.Clockwise, true, true);
        }
        sg.Freeze();
        var pen = new Pen(Frozen(col), d * 0.16) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        dc.DrawGeometry(null, pen, sg);
    }

    private static void DrawWaveEye(DrawingContext dc, double x, double y, double w, double h, Brush fill, int side, double time)
    {
        const int bars = 4;
        var bw = w / 6;
        var gap = (w - bars * bw) / (bars - 1);
        for (var k = 0; k < bars; k++)
        {
            var amp = 0.25 + 0.75 * Math.Abs(Math.Sin(time * 7 + k * 0.9 + side));
            var bh = h * amp;
            var bx = x - w / 2 + k * (bw + gap);
            dc.DrawRoundedRectangle(fill, null, new Rect(bx, y - bh / 2, bw, bh), bw / 2, bw / 2);
        }
    }

    private static void DrawPixelX(DrawingContext dc, double x, double y, double size, Rgba col, double time)
    {
        if ((int)(time * 9) % 11 == 0) return; // the broken eye flickers
        const int n = 5;
        var px = size / n;
        var b = Frozen(col);
        for (var i = 0; i < n; i++)
            for (var j = 0; j < n; j++)
                if (i == j || i + j == n - 1)
                    dc.DrawRectangle(b, null, new Rect(x - size / 2 + i * px + 0.5, y - size / 2 + j * px + 0.5, Math.Max(0, px - 1), Math.Max(0, px - 1)));
    }

    private static void DrawMatrixRain(DrawingContext dc, Geometry clip, double ex, double ey, double w, double h, int side, double time)
    {
        dc.PushClip(clip);
        const int cols = 4;
        var cw = w / cols;
        var sq = cw * 0.62;
        for (var k = 0; k < cols; k++)
        {
            var speed = h * (1.4 + (k % 3) * 0.45);
            var span = h + sq * 4;
            var head = (time * speed + (k * 13.7 + side * 5)) % span - sq * 2;
            var x = ex - w / 2 + k * cw + (cw - sq) / 2;
            var top = ey - h / 2;
            for (var tr = 0; tr < 3; tr++)
            {
                var a = (byte)(tr switch { 0 => 255, 1 => 140, _ => 60 });
                dc.DrawRectangle(Frozen(new Rgba(0xC8, 0xFF, 0xD8, a)), null, new Rect(x, top + head - tr * sq * 1.25, sq, sq));
            }
        }
        dc.Pop();
    }

    private static void DrawOverlays(DrawingContext dc, FaceLayout layout, FaceOverlay o, Rgba col, double time, double dpi)
    {
        if (o == FaceOverlay.None) return;
        double W = layout.Size.Width, H = layout.Size.Height, baseW = layout.BaseWidth, baseH = layout.BaseHeight;
        double left = layout.OverlayLeft, right = layout.OverlayRight;
        var brush = Frozen(col);

        if (o.HasFlag(FaceOverlay.Sparkles))
        {
            var spots = new[] { (left, H * 0.22), (right, H * 0.3), (W / 2, H * 0.1) };
            for (var i = 0; i < spots.Length; i++)
            {
                var s = baseH * 0.2 * (0.55 + 0.45 * Math.Abs(Math.Sin(time * 5 + i * 1.7)));
                DrawStar(dc, spots[i].Item1, spots[i].Item2, s, Frozen(Rgba.Mix(col, new Rgba(255, 255, 255), 0.6)));
            }
        }
        if (o.HasFlag(FaceOverlay.Bubble))
        {
            var bw = baseW * 1.15; var bh = baseH * 0.55;
            var bx = right - bw / 2; var by = H * 0.08;
            dc.DrawRoundedRectangle(brush, null, new Rect(bx, by, bw, bh), bh / 2.2, bh / 2.2);
            for (var i = 0; i < 3; i++)
            {
                var a = (byte)(120 + 135 * Math.Max(0, Math.Sin(time * 6 - i * 0.8)));
                dc.DrawEllipse(Frozen(Ink with { A = a }), null, new Point(bx + bw * (0.28 + i * 0.22), by + bh / 2), bh * 0.12, bh * 0.12);
            }
        }
        if (o.HasFlag(FaceOverlay.Clock))
        {
            var r = baseH * 0.28; var c = new Point(right, H * 0.3);
            var pen = new Pen(brush, Math.Max(1.2, r * 0.18));
            dc.DrawEllipse(null, pen, c, r, r);
            var a = time * 3;
            dc.DrawLine(pen, c, new Point(c.X + Math.Sin(a) * r * 0.75, c.Y - Math.Cos(a) * r * 0.75));
            dc.DrawLine(pen, c, new Point(c.X + r * 0.45, c.Y));
        }
        if (o.HasFlag(FaceOverlay.Battery))
        {
            var bw = baseW * 0.95; var bh = baseH * 0.42; var bx = right - bw / 2; var by = H * 0.18;
            var pen = new Pen(brush, 1.2);
            dc.DrawRoundedRectangle(null, pen, new Rect(bx, by, bw, bh), 1.5, 1.5);
            dc.DrawRectangle(brush, null, new Rect(bx + bw, by + bh * 0.3, bw * 0.1, bh * 0.4));
            if ((int)(time * 2) % 2 == 0)
                dc.DrawRectangle(Frozen(Rgba.FromArgb(FaceLibrary.Red)), null, new Rect(bx + 2, by + 2, Math.Max(0, (bw - 4) * 0.2), Math.Max(0, bh - 4)));
        }
        if (o.HasFlag(FaceOverlay.Notes))
        {
            for (var i = 0; i < 2; i++)
            {
                var f = (time * 0.6 + i * 0.5) % 1;
                var a = (byte)(255 * (1 - f));
                DrawGlyph(dc, i == 0 ? "♪" : "♫", left - i * baseW * 0.3, H * 0.75 - f * H * 0.6, baseH * 0.48, col with { A = a }, dpi);
            }
        }
        if (o.HasFlag(FaceOverlay.Question))
            DrawGlyph(dc, "?", right, H * 0.32 + Math.Sin(time * 3) * H * 0.04, baseH * 0.62, col, dpi);
        if (o.HasFlag(FaceOverlay.Zzz))
        {
            for (var i = 0; i < 3; i++)
            {
                var f = (time * 0.4 + i / 3.0) % 1;
                DrawGlyph(dc, "z", right + f * baseW * 0.5, H * 0.6 - f * H * 0.5, baseH * (0.25 + f * 0.3), col with { A = (byte)(230 * (1 - f)) }, dpi);
            }
        }
        if (o.HasFlag(FaceOverlay.Warning))
        {
            var s = baseH * 0.5; var c = new Point(right, H * 0.32);
            var tri = new StreamGeometry();
            using (var ctx = tri.Open())
            {
                ctx.BeginFigure(new Point(c.X, c.Y - s * 0.55), true, true);
                ctx.LineTo(new Point(c.X + s * 0.55, c.Y + s * 0.45), true, false);
                ctx.LineTo(new Point(c.X - s * 0.55, c.Y + s * 0.45), true, false);
            }
            tri.Freeze();
            dc.DrawGeometry(Frozen(Rgba.FromArgb(FaceLibrary.Amber)), null, tri);
            DrawGlyph(dc, "!", c.X, c.Y + s * 0.05, s * 0.7, Ink, dpi);
        }
        if (o.HasFlag(FaceOverlay.Check))
        {
            var r = baseH * 0.3 * (1 + 0.06 * Math.Sin(time * 6));
            var c = new Point(right, H * 0.3);
            dc.DrawEllipse(Frozen(Rgba.FromArgb(FaceLibrary.Green)), null, c, r, r);
            var tick = new StreamGeometry();
            using (var ctx = tick.Open())
            {
                ctx.BeginFigure(new Point(c.X - r * 0.45, c.Y + r * 0.02), false, false);
                ctx.LineTo(new Point(c.X - r * 0.1, c.Y + r * 0.38), true, true);
                ctx.LineTo(new Point(c.X + r * 0.5, c.Y - r * 0.35), true, true);
            }
            tick.Freeze();
            var pen = new Pen(Frozen(Ink), Math.Max(1.4, r * 0.28)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            dc.DrawGeometry(null, pen, tick);
        }
    }

    private static void DrawStar(DrawingContext dc, double x, double y, double s, Brush b)
    {
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            var i = s * 0.25;
            ctx.BeginFigure(new Point(x, y - s), true, true);
            ctx.PolyLineTo(new[]
            {
                new Point(x + i, y - i), new Point(x + s, y), new Point(x + i, y + i),
                new Point(x, y + s), new Point(x - i, y + i), new Point(x - s, y), new Point(x - i, y - i),
            }, true, false);
        }
        g.Freeze();
        dc.DrawGeometry(b, null, g);
    }

    private static void DrawGlyph(DrawingContext dc, string text, double x, double y, double size, Rgba c, double dpi)
    {
        if (size < 1) return;
        var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, GlyphFace, size, Frozen(c), dpi);
        dc.DrawText(ft, new Point(x - ft.Width / 2, y - ft.Height / 2));
    }

    private static SolidColorBrush Frozen(Rgba c)
    {
        var brush = new SolidColorBrush(ToColor(c));
        brush.Freeze();
        return brush;
    }
}
