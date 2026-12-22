using System;
using System.Windows.Interop;
using DeskBot.Core.Input;
using static DeskBot.App.Infrastructure.Windows.NativeMethods;

namespace DeskBot.App.Infrastructure.Windows;

/// <summary>RegisterHotKey-аар global shortcut. Keyboard input уншихгүй — зөвхөн тухайн хослолыг Windows мэдэгдэнэ.</summary>
/// <param name="id">Unique within the window.</param>
internal sealed class GlobalHotkey(int id) : IDisposable
{
    private HwndSource? _source;
    private bool _registered;

    public event Action? Pressed;

    public string? LastError { get; private set; }

    public bool Register(IntPtr hwnd, string gesture)
    {
        Unregister();
        if (HotkeySpec.TryParse(gesture, out var spec) is var error && spec is null)
        {
            LastError = Describe(error);
            return false;
        }
        _source ??= HwndSource.FromHwnd(hwnd);
        _source.AddHook(WndProc);
        _registered = RegisterHotKey(hwnd, id, (uint)spec.Modifiers | MOD_NOREPEAT, spec.VirtualKey);
        LastError = _registered ? null : $"'{gesture}' өөр програм ашиглаж байна.";
        return _registered;
    }

    public static string Describe(HotkeyError error) => error switch
    {
        HotkeyError.TypesCharacter => "Энэ хослол тэмдэгт бичдэг. Ctrl эсвэл Win нэмнэ үү.",
        HotkeyError.NeedsModifier => "Ctrl, Alt, Shift эсвэл Win нэмнэ үү.",
        _ => "Буруу формат. Жишээ: Ctrl+Alt+Space, Win+Shift+D",
    };

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY && wParam.ToInt32() == id)
        {
            Pressed?.Invoke();
            handled = true;
        }
        return IntPtr.Zero;
    }

    private void Unregister()
    {
        if (_source is null) return;
        if (_registered) UnregisterHotKey(_source.Handle, id);
        _source.RemoveHook(WndProc);
        _registered = false;
    }

    public void Dispose()
    {
        Unregister();
        _source = null;
    }
}
