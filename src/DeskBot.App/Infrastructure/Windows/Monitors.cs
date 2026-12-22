using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using DeskBot.Core.Geometry;
using DeskBot.Core.Island;
using static DeskBot.App.Infrastructure.Windows.NativeMethods;

namespace DeskBot.App.Infrastructure.Windows;

/// <summary>One monitor, in physical pixels.</summary>
/// <param name="DeviceName">"\\.\DISPLAY1": short, but Windows can renumber it.</param>
internal sealed record MonitorInfo(IntPtr Handle, string DeviceName, RECT Bounds, RECT WorkArea, bool IsPrimary, double Scale)
{
    /// <summary>The device interface path identifies the monitor and its port; the short name is the fallback.</summary>
    public string Id { get; } = Monitors.DevicePath(DeviceName) ?? DeviceName;

    public MonitorGeometry Geometry => new(Id, Bounds.ToRectD(), Scale, IsPrimary, DeviceName);

    public string DisplayLabel => $"{(IsPrimary ? "★ " : "")}{DeviceName.Replace(@"\\.\", "")} — {Bounds.Width}×{Bounds.Height} @ {Scale * 100:0}%";
}

internal static class RectExtensions
{
    public static RectD ToRectD(this RECT r) => new(r.Left, r.Top, r.Width, r.Height);
}

internal static class Monitors
{
    public static List<MonitorInfo> All()
    {
        var list = new List<MonitorInfo>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr h, IntPtr _, ref RECT __, IntPtr ___) =>
        {
            var info = From(h);
            if (info is not null) list.Add(info);
            return true;
        }, IntPtr.Zero);
        return list;
    }

    /// <summary>The remembered monitor (or the short name v0.1 saved), else the primary one. Null while no display is attached.</summary>
    public static MonitorInfo? Resolve(string id)
    {
        var all = All();
        var found = IslandPlacement.Resolve(all.ConvertAll(m => m.Geometry), id);
        return all.FirstOrDefault(m => m.Id == found?.Id);
    }

    public static string? DevicePath(string deviceName)
    {
        var info = new DISPLAY_DEVICE { cb = Marshal.SizeOf<DISPLAY_DEVICE>() };
        return EnumDisplayDevices(deviceName, 0, ref info, EDD_GET_DEVICE_INTERFACE_NAME) && info.DeviceID.Length > 0
            ? info.DeviceID : null;
    }

    public static MonitorInfo? FromPoint(int x, int y) => From(MonitorFromPoint(new POINT(x, y), MONITOR_DEFAULTTONEAREST));

    private static MonitorInfo? From(IntPtr h)
    {
        if (h == IntPtr.Zero) return null;
        var mi = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>() };
        if (!GetMonitorInfo(h, ref mi)) return null;
        double scale = 1;
        try
        {
            if (GetDpiForMonitor(h, 0, out var dx, out _) == 0 && dx > 0) scale = dx / 96.0;
        }
        catch (DllNotFoundException) { /* older than Windows 8.1 */ }
        return new MonitorInfo(h, mi.szDevice, mi.rcMonitor, mi.rcWork, (mi.dwFlags & MONITORINFOF_PRIMARY) != 0, scale);
    }
}
