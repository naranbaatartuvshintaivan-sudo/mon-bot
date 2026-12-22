namespace DeskBot.Core.Computer;

/// <summary>Key names of the computer use model ("Control+A", "Enter", "Meta") as Windows virtual-key codes.</summary>
public static class KeyNames
{
    public const ushort Enter = 0x0D, Delete = 0x2E, Shift = 0x10, Windows = 0x5B;

    private static readonly Dictionary<string, ushort> Named = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Control"] = 0x11, ["Ctrl"] = 0x11, ["ControlOrMeta"] = 0x11,
        ["Shift"] = Shift, ["Alt"] = 0x12, ["Option"] = 0x12,
        ["Meta"] = Windows, ["Win"] = Windows, ["Windows"] = Windows, ["Super"] = Windows, ["Command"] = Windows, ["Cmd"] = Windows,
        ["Enter"] = Enter, ["Return"] = Enter, ["Tab"] = 0x09, ["Escape"] = 0x1B, ["Esc"] = 0x1B, ["Space"] = 0x20, [" "] = 0x20,
        ["Backspace"] = 0x08, ["Delete"] = Delete, ["Del"] = Delete, ["Insert"] = 0x2D, ["Home"] = 0x24, ["End"] = 0x23,
        ["PageUp"] = 0x21, ["Page_Up"] = 0x21, ["PageDown"] = 0x22, ["Page_Down"] = 0x22,
        ["Left"] = 0x25, ["ArrowLeft"] = 0x25, ["Up"] = 0x26, ["ArrowUp"] = 0x26,
        ["Right"] = 0x27, ["ArrowRight"] = 0x27, ["Down"] = 0x28, ["ArrowDown"] = 0x28,
        ["CapsLock"] = 0x14, ["PrintScreen"] = 0x2C, ["ContextMenu"] = 0x5D,
        ["Plus"] = 0x6B, ["Minus"] = 0xBD, ["-"] = 0xBD, ["="] = 0xBB, ["Equal"] = 0xBB, [","] = 0xBC, ["."] = 0xBE, ["/"] = 0xBF,
        [";"] = 0xBA, ["'"] = 0xDE, ["["] = 0xDB, ["]"] = 0xDD, ["\\"] = 0xDC, ["`"] = 0xC0,
    };

    /// <summary>These need KEYEVENTF_EXTENDEDKEY; without it Windows reports the number pad.</summary>
    public static bool IsExtended(ushort vk) => vk is >= 0x21 and <= 0x28 or 0x2C or 0x2D or 0x2E or 0x5B or 0x5C or 0x5D;

    /// <summary>Codes in the order they are pressed, or null when a name is unknown. Each item may itself be "Control+A".</summary>
    public static IReadOnlyList<ushort>? Chord(IEnumerable<string> names)
    {
        var codes = new List<ushort>();
        foreach (var name in names)
        {
            // " " is a key and must not be trimmed away; "+" on its own is the plus key.
            string[] parts = name is " " or "+" ? [name] : name.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            foreach (var part in parts)
            {
                if (Code(part) is not { } code) return null;
                codes.Add(code);
            }
        }
        return codes.Count is > 0 and <= 5 ? codes : null;
    }

    private static ushort? Code(string name)
    {
        if (name == "+") return 0x6B;
        if (Named.TryGetValue(name, out var code)) return code;
        if (name.Length == 1 && char.IsAsciiLetterOrDigit(name[0])) return char.ToUpperInvariant(name[0]);
        return name.Length is 2 or 3 && name[0] is 'F' or 'f' && int.TryParse(name.AsSpan(1), out var n) && n is >= 1 and <= 24
            ? (ushort)(0x6F + n) : null;
    }
}
