using System.Text.Json.Nodes;
using DeskBot.Core.Geometry;

namespace DeskBot.Core.Computer;

public enum MouseButton { Left, Right, Middle }

/// <summary>One validated step. Coordinates are on the model's 0..999 grid; <see cref="ScreenMap"/> makes them pixels.</summary>
public abstract record ComputerAction
{
    public sealed record Click(Vec2 At, MouseButton Button = MouseButton.Left, int Count = 1) : ComputerAction;
    public sealed record Move(Vec2 At) : ComputerAction;
    public sealed record Press(Vec2? At, bool Down) : ComputerAction;
    public sealed record Drag(Vec2 From, Vec2 To) : ComputerAction;
    /// <param name="Dx">Pixels to the right.</param>
    /// <param name="Dy">Pixels down.</param>
    public sealed record Scroll(Vec2? At, int Dx, int Dy) : ComputerAction;
    public sealed record TypeText(string Text, bool Enter) : ComputerAction;
    /// <summary>Held together, for example Ctrl+S.</summary>
    public sealed record Keys(IReadOnlyList<ushort> Codes) : ComputerAction;
    public sealed record Hold(IReadOnlyList<ushort> Codes, bool Down) : ComputerAction;
    public sealed record Navigate(Uri Url) : ComputerAction;
    public sealed record Wait(double Seconds) : ComputerAction;
    public sealed record Look : ComputerAction;

    public const int MaxText = 4000;

    /// <summary>Reads one predefined function of the computer use tool. Returns null with a reason when it cannot be done.</summary>
    public static ComputerAction? Parse(string name, JsonObject args, out string error)
    {
        error = "";
        var at = Point(args, "x", "y");
        ComputerAction? action = name switch
        {
            "click" => at is { } p ? new Click(p) : null,
            "double_click" => at is { } p ? new Click(p, Count: 2) : null,
            "triple_click" => at is { } p ? new Click(p, Count: 3) : null,
            "middle_click" => at is { } p ? new Click(p, MouseButton.Middle) : null,
            "right_click" => at is { } p ? new Click(p, MouseButton.Right) : null,
            "move" => at is { } p ? new Move(p) : null,
            "mouse_down" => new Press(at, true),
            "mouse_up" => new Press(at, false),
            "drag_and_drop" => Point(args, "start_x", "start_y") is { } a && Point(args, "end_x", "end_y") is { } b ? new Drag(a, b) : null,
            "scroll" => ParseScroll(args, at),
            "type" => Str(args, "text") is { Length: > 0 and <= MaxText } text ? new TypeText(text, Flag(args, "press_enter")) : null,
            "press_key" => KeyNames.Chord([Str(args, "key")]) is { } k ? new Keys(k) : null,
            "hotkey" => KeyNames.Chord(List(args, "keys")) is { } k ? new Keys(k) : null,
            "key_down" => KeyNames.Chord([Str(args, "key")]) is { } k ? new Hold(k, true) : null,
            "key_up" => KeyNames.Chord([Str(args, "key")]) is { } k ? new Hold(k, false) : null,
            "go_back" => new Keys(KeyNames.Chord(["Alt", "Left"])!),
            "go_forward" => new Keys(KeyNames.Chord(["Alt", "Right"])!),
            "navigate" => WebAddress(Str(args, "url")) is { } url ? new Navigate(url) : null,
            "wait" => new Wait(Math.Clamp(Number(args, "seconds") ?? 1, 0.2, 10)),
            "take_screenshot" => new Look(),
            _ => null,
        };
        if (action is null) error = $"{name} is not supported or its arguments are not valid";
        return action;
    }

    /// <summary>Only http and https: file:, javascript: and app protocols could run things.</summary>
    public static Uri? WebAddress(string text)
    {
        if (text.Length is 0 or > 2048) return null;
        if (!text.Contains("://", StringComparison.Ordinal)) text = "https://" + text;
        return Uri.TryCreate(text, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
            && uri.Host.Length > 0 && uri.UserInfo.Length == 0 ? uri : null;
    }

    private static Scroll? ParseScroll(JsonObject args, Vec2? at)
    {
        var amount = (int)Math.Clamp(Number(args, "magnitude_in_pixels") ?? 300, 20, 5000);
        return Str(args, "direction").ToUpperInvariant() switch
        {
            "UP" => new Scroll(at, 0, -amount),
            "DOWN" => new Scroll(at, 0, amount),
            "LEFT" => new Scroll(at, -amount, 0),
            "RIGHT" => new Scroll(at, amount, 0),
            _ => null,
        };
    }

    private static Vec2? Point(JsonObject args, string x, string y) =>
        Number(args, x) is { } px && Number(args, y) is { } py ? new Vec2(px, py) : null;

    private static string Str(JsonObject args, string key) => args[key] is JsonValue v && v.TryGetValue<string>(out var s) ? s : "";
    private static bool Flag(JsonObject args, string key) => args[key] is JsonValue v && v.TryGetValue<bool>(out var b) && b;
    private static double? Number(JsonObject args, string key) =>
        args[key] is JsonValue v && v.TryGetValue<double>(out var d) && double.IsFinite(d) ? d : null;

    private static string[] List(JsonObject args, string key) => args[key] switch
    {
        JsonArray a => [.. a.Select(n => n is JsonValue v && v.TryGetValue<string>(out var s) ? s : "")],
        JsonValue v when v.TryGetValue<string>(out var s) => [s],
        _ => [],
    };
}

/// <summary>The model's 0..999 grid laid over one monitor, in physical pixels.</summary>
public readonly record struct ScreenMap(RectD Monitor)
{
    public (int X, int Y) ToPixels(Vec2 p) => (
        (int)Math.Clamp(Monitor.X + p.X / 1000 * Monitor.Width, Monitor.X, Monitor.Right - 1),
        (int)Math.Clamp(Monitor.Y + p.Y / 1000 * Monitor.Height, Monitor.Y, Monitor.Bottom - 1));
}
