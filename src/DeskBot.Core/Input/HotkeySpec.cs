using System.Globalization;

namespace DeskBot.Core.Input;

/// <summary>Values match the MOD_* flags of RegisterHotKey.</summary>
[Flags]
public enum HotkeyModifiers
{
    None = 0,
    Alt = 1,
    Control = 2,
    Shift = 4,
    Win = 8,
}

public enum HotkeyError
{
    None,
    Empty,
    UnknownKey,
    UnknownModifier,
    /// <summary>Only function keys may be used without a modifier.</summary>
    NeedsModifier,
    /// <summary>The combination types a character, so a global hotkey would block typing it everywhere.</summary>
    TypesCharacter,
}

/// <summary>
/// A global hotkey such as "Ctrl+Alt+Space". Port of HotkeySpec (ControlCenterLogic.swift) with
/// Windows virtual-key codes. macOS names (Option, Cmd) are understood; Cmd becomes Win.
/// </summary>
public sealed record HotkeySpec(string Key, uint VirtualKey, HotkeyModifiers Modifiers)
{
    /// <param name="typesCharacter">
    /// Asks the active keyboard layout whether a virtual key types something with Ctrl+Alt held
    /// (AltGr on many layouts). The boolean is true when Shift is part of the combination.
    /// </param>
    public static HotkeyError TryParse(string? text, out HotkeySpec? spec, Func<uint, bool, bool>? typesCharacter = null)
    {
        spec = null;
        var parts = (text ?? "").Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0) return HotkeyError.Empty;

        var mods = HotkeyModifiers.None;
        foreach (var part in parts[..^1])
        {
            var mod = part.ToUpperInvariant() switch
            {
                "CTRL" or "CONTROL" => HotkeyModifiers.Control,
                "ALT" or "OPTION" or "OPT" => HotkeyModifiers.Alt,
                "SHIFT" => HotkeyModifiers.Shift,
                "WIN" or "WINDOWS" or "CMD" or "COMMAND" => HotkeyModifiers.Win,
                _ => HotkeyModifiers.None,
            };
            if (mod == HotkeyModifiers.None) return HotkeyError.UnknownModifier;
            mods |= mod;
        }

        if (!TryKey(parts[^1].ToUpperInvariant(), out var key, out var vk, out var types)) return HotkeyError.UnknownKey;
        var isFunctionKey = vk is >= 0x70 and <= 0x7B;
        if (mods == HotkeyModifiers.None && !isFunctionKey) return HotkeyError.NeedsModifier;
        if (types)
        {
            const HotkeyModifiers altGr = HotkeyModifiers.Control | HotkeyModifiers.Alt;
            if ((mods & ~(HotkeyModifiers.Alt | HotkeyModifiers.Shift)) == 0) return HotkeyError.TypesCharacter;
            if ((mods & ~HotkeyModifiers.Shift) == altGr && typesCharacter?.Invoke(vk, mods.HasFlag(HotkeyModifiers.Shift)) == true)
                return HotkeyError.TypesCharacter;
        }

        spec = new HotkeySpec(key, vk, mods);
        return HotkeyError.None;
    }

    private static bool TryKey(string k, out string name, out uint vk, out bool types)
    {
        (name, vk, types) = k switch
        {
            "SPACE" => ("Space", 0x20u, true),
            "RETURN" or "ENTER" => ("Enter", 0x0Du, false),
            "TAB" => ("Tab", 0x09u, false),
            "ESC" or "ESCAPE" => ("Esc", 0x1Bu, false),
            [(>= 'A' and <= 'Z') or (>= '0' and <= '9')] => (k, k[0], true), // these VK codes equal ASCII
            ['F', (>= '1' and <= '9'), ..] when int.TryParse(k.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n <= 12
                => (k, 0x6Fu + (uint)n, false),
            _ => ("", 0u, false),
        };
        return vk != 0;
    }

    /// <summary>The form that is saved and shown: "Ctrl+Alt+Shift+Win+Key".</summary>
    public override string ToString()
    {
        var parts = new List<string>(5);
        if (Modifiers.HasFlag(HotkeyModifiers.Control)) parts.Add("Ctrl");
        if (Modifiers.HasFlag(HotkeyModifiers.Alt)) parts.Add("Alt");
        if (Modifiers.HasFlag(HotkeyModifiers.Shift)) parts.Add("Shift");
        if (Modifiers.HasFlag(HotkeyModifiers.Win)) parts.Add("Win");
        parts.Add(Key);
        return string.Join('+', parts);
    }
}
