using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using DeskBot.Core.Computer;

namespace DeskBot.App.Infrastructure.Windows;

/// <summary>
/// Mouse and keyboard through SendInput. Windows drops input aimed at apps that run as administrator,
/// which is a limit DeskBot keeps: it never asks for elevation.
/// </summary>
internal sealed class InputSender
{
    private const uint MOVE = 0x0001, WHEEL = 0x0800, HWHEEL = 0x1000;
    private const uint KEY_EXTENDED = 1, KEY_UP = 2, KEY_UNICODE = 4;
    private const int WheelNotch = 120;
    /// <summary>A usual browser scrolls about this many pixels per wheel notch.</summary>
    private const double PixelsPerNotch = 100;

    private readonly HashSet<ushort> _heldKeys = new();
    private bool _heldMouse;

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT { public int dx, dy, mouseData; public uint dwFlags, time; public IntPtr dwExtraInfo; }

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT { public uint type; public InputUnion u; }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, INPUT[] inputs, int size);

    [DllImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetCursorPos(int x, int y);

    public void MoveTo(int x, int y)
    {
        SetCursorPos(x, y);
        Send(Mouse(MOVE)); // a zero move, so the window below gets its hover event
    }

    public async Task ClickAsync(MouseButton button, int count, CancellationToken ct)
    {
        var (down, up) = Flags(button);
        for (var i = 0; i < count; i++)
        {
            Send(Mouse(down));
            await Task.Delay(30, CancellationToken.None); // never leave the button down
            Send(Mouse(up));
            if (i + 1 < count) await Task.Delay(60, ct);
        }
    }

    public void HoldMouse(bool down)
    {
        if (down == _heldMouse) return;
        _heldMouse = down;
        var (d, u) = Flags(MouseButton.Left);
        Send(Mouse(down ? d : u));
    }

    public void Scroll(int dx, int dy)
    {
        if (dy != 0) Send(Mouse(WHEEL, Notches(-dy)));
        if (dx != 0) Send(Mouse(HWHEEL, Notches(dx)));

        static int Notches(int pixels) => (int)Math.Round(pixels / PixelsPerNotch * WheelNotch);
    }

    public void Press(IReadOnlyList<ushort> chord)
    {
        Send([.. chord.Select(k => Key(k, false)), .. chord.Reverse().Select(k => Key(k, true))]);
    }

    public void Hold(IReadOnlyList<ushort> chord, bool down)
    {
        foreach (var k in chord)
        {
            if (down) _heldKeys.Add(k); else _heldKeys.Remove(k);
            Send(Key(k, !down));
        }
    }

    /// <summary>Types any character, Mongolian too, whatever the keyboard layout is.</summary>
    public async Task TypeAsync(string text, CancellationToken ct)
    {
        foreach (var chunk in text.ReplaceLineEndings("\n").Chunk(20))
        {
            ct.ThrowIfCancellationRequested();
            var inputs = new List<INPUT>(chunk.Length * 2);
            foreach (var c in chunk)
            {
                if (c is '\n' or '\t')
                {
                    ushort vk = c == '\n' ? KeyNames.Enter : (ushort)0x09;
                    inputs.Add(Key(vk, false));
                    inputs.Add(Key(vk, true));
                    continue;
                }
                inputs.Add(Unicode(c, false));
                inputs.Add(Unicode(c, true));
            }
            Send([.. inputs]);
            await Task.Delay(15, ct);
        }
    }

    /// <summary>Lets go of everything a stopped task was still holding.</summary>
    public void ReleaseAll()
    {
        HoldMouse(false);
        Hold([.. _heldKeys], false);
    }

    private static void Send(params INPUT[] inputs)
    {
        if (inputs.Length > 0 && SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>()) != inputs.Length)
            throw new InvalidOperationException("Windows did not accept the input");
    }

    private static (uint Down, uint Up) Flags(MouseButton b) => b switch
    {
        MouseButton.Right => (0x0008u, 0x0010u),
        MouseButton.Middle => (0x0020u, 0x0040u),
        _ => (0x0002u, 0x0004u),
    };

    private static INPUT Mouse(uint flags, int data = 0) =>
        new() { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = flags, mouseData = data } } };

    private static INPUT Key(ushort vk, bool up) => new()
    {
        type = 1,
        u = new InputUnion { ki = new KEYBDINPUT { wVk = vk, dwFlags = (up ? KEY_UP : 0) | (KeyNames.IsExtended(vk) ? KEY_EXTENDED : 0) } },
    };

    private static INPUT Unicode(char c, bool up) =>
        new() { type = 1, u = new InputUnion { ki = new KEYBDINPUT { wScan = c, dwFlags = KEY_UNICODE | (up ? KEY_UP : 0) } } };
}
