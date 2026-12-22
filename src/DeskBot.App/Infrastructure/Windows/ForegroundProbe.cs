using System;
using System.Text;
using DeskBot.Core.Geometry;
using DeskBot.Core.Island;
using DeskBot.Core.Monitoring;
using static DeskBot.App.Infrastructure.Windows.NativeMethods;

namespace DeskBot.App.Infrastructure.Windows;

/// <summary>What the foreground window means for the Island. Reads bounds and class only, never titles or content.</summary>
internal static class ForegroundProbe
{
    private const int QUNS_RUNNING_D3D_FULL_SCREEN = 3;
    private const int QUNS_PRESENTATION_MODE = 4;

    /// <summary>Null for the desktop, the taskbar, a minimized window or DeskBot itself.</summary>
    public static ForegroundWindow? Read(MonitorInfo island)
    {
        var fg = GetForegroundWindow();
        if (IsOwnOrShell(fg) || IsIconic(fg) || !GetWindowRect(fg, out var r)) return null;
        return new ForegroundWindow(r.ToRectD(), IsZoomed(fg), OnMonitor(fg, island));
    }

    /// <summary>Game mode: a game, video or slide show covers the Island's monitor.</summary>
    public static bool IsFullscreen(MonitorInfo island)
    {
        var fg = GetForegroundWindow();
        if (IsOwnOrShell(fg) || !OnMonitor(fg, island)) return false;
        if (SHQueryUserNotificationState(out var state) == 0 && state is QUNS_RUNNING_D3D_FULL_SCREEN or QUNS_PRESENTATION_MODE)
            return true;
        var hasCaption = (GetWindowLongPtr(fg, GWL_STYLE).ToInt64() & WS_CAPTION) == WS_CAPTION;
        return GetWindowRect(fg, out var r) && FullscreenRules.IsFullscreen(r.ToRectD(), island.Bounds.ToRectD(), false, hasCaption);
    }

    public static bool IsOwn(IntPtr hwnd)
    {
        GetWindowThreadProcessId(hwnd, out var pid);
        return pid == Environment.ProcessId;
    }

    private static bool OnMonitor(IntPtr hwnd, MonitorInfo island) =>
        MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST) == island.Handle;

    private static bool IsOwnOrShell(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || hwnd == GetShellWindow() || hwnd == GetDesktopWindow() || IsOwn(hwnd)) return true;
        var name = new StringBuilder(64);
        GetClassName(hwnd, name, name.Capacity);
        return name.ToString() is "WorkerW" or "Progman" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd";
    }
}
