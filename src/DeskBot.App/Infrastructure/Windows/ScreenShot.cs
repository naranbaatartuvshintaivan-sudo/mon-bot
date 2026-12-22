using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using DeskBot.Core.Geometry;

namespace DeskBot.App.Infrastructure.Windows;

/// <summary>One monitor as a PNG in memory. Nothing is written to disk.</summary>
internal static class ScreenShot
{
    /// <summary>Wide enough to read normal text; larger pictures only cost upload time.</summary>
    private const int MaxWidth = 1440;

    public static byte[] Take(RectD monitor)
    {
        using var full = new Bitmap((int)monitor.Width, (int)monitor.Height, PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(full))
            g.CopyFromScreen((int)monitor.X, (int)monitor.Y, 0, 0, full.Size);
        if (full.Width <= MaxWidth) return Png(full);

        using var small = new Bitmap(MaxWidth, (int)Math.Round(full.Height * (double)MaxWidth / full.Width), PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(small))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            g.DrawImage(full, 0, 0, small.Width, small.Height);
        }
        return Png(small);
    }

    private static byte[] Png(Bitmap bitmap)
    {
        using var ms = new MemoryStream();
        bitmap.Save(ms, ImageFormat.Png);
        return ms.ToArray();
    }
}
