using System.Globalization;
using DeskBot.Core.Settings;

namespace DeskBot.Core.Expressions;

/// <summary>Port of FaceColor.swift.</summary>
public readonly record struct Rgba(byte R, byte G, byte B, byte A = 255)
{
    public static readonly Rgba Classic = new(0x33, 0xE1, 0xFF);

    public static Rgba FromArgb(uint argb) => new((byte)(argb >> 16), (byte)(argb >> 8), (byte)argb, (byte)(argb >> 24));

    /// <summary>"#RRGGBB"; anything else gives the Classic cyan.</summary>
    public static Rgba ParseHex(string? hex) =>
        AppSettings.IsHexColor(hex)
            ? FromArgb(0xFF000000 | uint.Parse(hex.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture))
            : Classic;

    public static Rgba Mix(Rgba x, Rgba y, double t)
    {
        t = Math.Clamp(t, 0, 1);
        byte L(byte p, byte q) => (byte)Math.Round(p + (q - p) * t, MidpointRounding.ToEven);
        return new Rgba(L(x.R, y.R), L(x.G, y.G), L(x.B, y.B), L(x.A, y.A));
    }

    public static Rgba Brighten(Rgba c, double k)
    {
        if (k > 1) return Mix(c, new Rgba(255, 255, 255, c.A), Math.Min(1, (k - 1) * 0.6));
        byte S(byte v) => (byte)Math.Max(0, v * k);
        return new Rgba(S(c.R), S(c.G), S(c.B), c.A);
    }

    public static Rgba Hsv(double h, double s, double v)
    {
        h = (h % 360 + 360) % 360;
        var c = v * s;
        var x = c * (1 - Math.Abs(h / 60 % 2 - 1));
        var m = v - c;
        var (r, g, b) = (int)(h / 60) switch
        {
            0 => (c, x, 0.0),
            1 => (x, c, 0.0),
            2 => (0.0, c, x),
            3 => (0.0, x, c),
            4 => (x, 0.0, c),
            _ => (c, 0.0, x),
        };
        byte Byte(double u) => (byte)Math.Clamp((u + m) * 255, 0, 255);
        return new Rgba(Byte(r), Byte(g), Byte(b));
    }
}

public static class FacePalette
{
    public static Rgba ThemeColor(FaceTheme theme, double time, string? customHex, bool secondary = false) => theme switch
    {
        FaceTheme.Aurora => secondary
            ? Rgba.Hsv(275 + 35 * Math.Sin(time * 0.45 + 1.3), 0.75, 1)
            : Rgba.Hsv(190 + 45 * Math.Sin(time * 0.6), 0.75, 1),
        FaceTheme.Matrix => secondary ? new(0x0F, 0x7A, 0x2E) : new(0x39, 0xFF, 0x6A),
        FaceTheme.Glitch => secondary ? new(0xFF, 0x3D, 0xF5) : new(0x7C, 0xF7, 0xFF),
        FaceTheme.Cyberpunk => secondary ? new(0xFF, 0xE1, 0x4D) : new(0xFF, 0x2E, 0x88),
        FaceTheme.Minimal => new(0xF2, 0xF5, 0xF7),
        FaceTheme.Custom => Rgba.ParseHex(customHex),
        _ => secondary ? new(0x2A, 0x7B, 0xFF) : Rgba.Classic,
    };

    /// <summary>A semantic color (red for Angry and Error, amber for LowBattery) wins over the theme.</summary>
    public static Rgba ColorOf(in FaceParameters p, FaceTheme theme, double time, string? customHex) =>
        p.SemanticColor is { } argb ? Rgba.FromArgb(argb) : ThemeColor(theme, time, customHex);

    public static Rgba Current(in FaceParameters from, in FaceParameters to, double t, double brightness,
        FaceTheme theme, double time, string? customHex) =>
        Rgba.Brighten(Rgba.Mix(ColorOf(from, theme, time, customHex), ColorOf(to, theme, time, customHex), t), brightness);
}
