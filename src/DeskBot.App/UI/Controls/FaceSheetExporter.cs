using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using DeskBot.Core.Expressions;
using DeskBot.Core.Settings;

namespace DeskBot.App.UI.Controls;

/// <summary>
/// Port of FaceSheetExporter.swift: draws every face into PNG files for review, without showing a window.
/// Run <c>DeskBot.exe --export-face-sheet &lt;folder&gt;</c>. Uses default settings, never the user's.
/// </summary>
internal static class FaceSheetExporter
{
    private const double CellWidth = 200, CellHeight = 62, PillWidth = 190, PillHeight = 34, FaceWidth = 114;
    private const double Scale = 3;

    private sealed record Cell(string Label, FaceSnapshot Snapshot, FaceStyle Style);

    public static void Export(string folder)
    {
        Directory.CreateDirectory(folder);
        Save(Path.Combine(folder, "expressions.png"), Expressions(), columns: 4);
        Save(Path.Combine(folder, "themes.png"), Themes(), columns: 5);
        Save(Path.Combine(folder, "shapes.png"), Shapes(), columns: 4);
    }

    private static FaceStyle Style(FaceTheme theme = FaceTheme.Classic, EyeShape shape = EyeShape.Rounded) =>
        FaceStyle.Of(new AppSettings { Theme = theme, EyeShape = shape }, reducedMotion: false, performanceMode: false);

    /// <summary>One second in: the transition is over, and the first blink (1.5 s) and wander (6 s) have not started.</summary>
    private static FaceSnapshot Animate(Expression e, double seconds = 1, (double X, double Y)? cursor = null)
    {
        var a = new FaceAnimator(random: () => 0.5);
        a.SetExpression(e);
        if (cursor is { } c) a.SetCursor(c.X, c.Y);
        for (var i = 0; i < (int)(seconds * 60); i++) a.Step(1.0 / 60);
        return FaceSnapshot.Of(a);
    }

    private static IEnumerable<Cell> Expressions()
    {
        foreach (var e in Enum.GetValues<Expression>()) yield return new(e.ToString(), Animate(e), Style());
        yield return new("look left", Animate(Expression.Idle, cursor: (-400, 0)), Style());
        yield return new("look right", Animate(Expression.Idle, cursor: (400, 0)), Style());
        yield return new("look down", Animate(Expression.Idle, cursor: (0, 400)), Style());
        yield return new("notice (cursor near)", Animate(Expression.Idle, cursor: (60, 20)), Style());
        yield return new("blink, half way", Animate(Expression.Idle, seconds: 1.58), Style());
    }

    private static IEnumerable<Cell> Themes() =>
        from theme in Enum.GetValues<FaceTheme>()
        from e in new[] { Expression.Idle, Expression.Happy, Expression.Listening, Expression.Music, Expression.Angry }
        select new Cell($"{theme} · {e}", Animate(e) with { Glitching = theme == FaceTheme.Glitch }, Style(theme));

    private static IEnumerable<Cell> Shapes() =>
        from e in new[] { Expression.Idle, Expression.Happy, Expression.Sleepy, Expression.Angry }
        from shape in Enum.GetValues<EyeShape>()
        select new Cell($"{shape} · {e}", Animate(e), Style(shape: shape));

    private static void Save(string file, IEnumerable<Cell> cells, int columns)
    {
        var list = cells.ToList();
        var rows = (list.Count + columns - 1) / columns;
        double width = columns * CellWidth + 20, height = rows * CellHeight + 20;

        var root = new ContainerVisual();
        var back = new DrawingVisual();
        using (var dc = back.RenderOpen()) dc.DrawRectangle(Fill(0x29, 0x29, 0x29), null, new Rect(0, 0, width, height));
        root.Children.Add(back);
        for (var i = 0; i < list.Count; i++)
        {
            var cell = Draw(list[i]);
            cell.Offset = new Vector(10 + i % columns * CellWidth, 10 + i / columns * CellHeight);
            root.Children.Add(cell);
        }

        var bitmap = new RenderTargetBitmap((int)(width * Scale), (int)(height * Scale), 96 * Scale, 96 * Scale, PixelFormats.Pbgra32);
        bitmap.Render(root);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(file);
        png.Save(stream);
    }

    private static ContainerVisual Draw(Cell cell)
    {
        var box = new ContainerVisual();
        var pill = new DrawingVisual();
        using (var dc = pill.RenderOpen())
        {
            dc.PushClip(new RectangleGeometry(new Rect(5, 0, PillWidth, PillHeight)));
            dc.DrawRoundedRectangle(Fill(0x05, 0x06, 0x08), null, new Rect(5, -20, PillWidth, PillHeight + 20), 17, 17);
            dc.Pop();
            var text = new FormattedText(cell.Label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface("Segoe UI"), 9, Fill(0xC0, 0xC0, 0xC0), Scale);
            dc.DrawText(text, new Point((CellWidth - text.Width) / 2, PillHeight + 5));
        }
        box.Children.Add(pill);

        var face = new DrawingVisual { Offset = new Vector((CellWidth - FaceWidth) / 2, 1) };
        using (var dc = face.RenderOpen())
            FaceRenderer.Draw(dc, new Size(FaceWidth, PillHeight - 2), cell.Snapshot, cell.Style, Scale);
        var glow = new DropShadowEffect { ShadowDepth = 0 };
        if (FaceRenderer.UpdateGlow(glow, cell.Snapshot, cell.Style)) face.Effect = glow;
        box.Children.Add(face);
        return box;
    }

    private static SolidColorBrush Fill(byte r, byte g, byte b) => new(Color.FromRgb(r, g, b));
}
