using DeskBot.Core.Geometry;

namespace DeskBot.Core.Monitoring;

/// <summary>A GetSystemTimes sample. Kernel time includes idle time.</summary>
public readonly record struct CpuTimes(ulong Idle, ulong Kernel, ulong User)
{
    public ulong Total => Kernel + User;

    /// <summary>Load between two samples, 0 to 100. Null when it is not known (first sample, or the counters went back).</summary>
    public static double? Usage(CpuTimes a, CpuTimes b)
    {
        if (b.Total <= a.Total || b.Idle < a.Idle) return null;
        double total = b.Total - a.Total, idle = b.Idle - a.Idle;
        return Math.Clamp(100 * (total - idle) / total, 0, 100);
    }
}

/// <param name="Percent">Null when unknown.</param>
public readonly record struct BatteryState(bool Present, int? Percent, bool OnAc)
{
    public const int LowPercent = 15;

    public static readonly BatteryState None = new(false, null, true);

    /// <summary>From the SYSTEM_POWER_STATUS fields. 255 means unknown; bit 128 of the flag means no battery.</summary>
    public static BatteryState FromPowerStatus(byte acLineStatus, byte batteryFlag, byte batteryLifePercent)
    {
        if (batteryFlag == 255 || (batteryFlag & 128) != 0) return None;
        return new(true, batteryLifePercent <= 100 ? batteryLifePercent : null, acLineStatus != 0);
    }

    public bool IsLow => Present && !OnAc && Percent <= LowPercent;
}

public static class FullscreenRules
{
    /// <summary>A window hides the Island only when it covers the Island's whole monitor, taskbar included.</summary>
    /// <param name="isOwnOrShell">True for DeskBot's own windows, the desktop and the taskbar.</param>
    /// <param name="hasCaption">Maximized windows have a caption; fullscreen ones do not.</param>
    public static bool IsFullscreen(RectD window, RectD monitor, bool isOwnOrShell, bool hasCaption) =>
        !isOwnOrShell && !hasCaption && window.Covers(monitor);
}
