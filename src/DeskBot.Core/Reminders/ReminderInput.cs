using System.Globalization;

namespace DeskBot.Core.Reminders;

public static class CalendarMonth
{
    /// <summary>Six weeks starting on Monday: always 42 days.</summary>
    public static IReadOnlyList<DateOnly> Grid(int year, int month)
    {
        var first = new DateOnly(year, month, 1);
        var start = first.AddDays(-(((int)first.DayOfWeek + 6) % 7));
        return Enumerable.Range(0, 42).Select(start.AddDays).ToArray();
    }

    public static (int Year, int Month) Shift(int year, int month, int delta)
    {
        var m = year * 12 + (month - 1) + delta;
        return (m / 12, m % 12 + 1);
    }
}

public static class ReminderInput
{
    /// <summary>
    /// "9:05", "09:05", "9.05", "0905" or "9" on the given day in the given time zone. Null when it is not a time,
    /// or when a daylight-saving change skips it.
    /// </summary>
    public static DateTimeOffset? ParseTime(string? text, DateOnly day, TimeZoneInfo zone)
    {
        var t = (text ?? "").Trim();
        int h, m = 0;
        var colon = t.IndexOfAny([':', '.']);
        if (colon >= 0)
        {
            if (!Number(t[..colon], out h) || !Number(t[(colon + 1)..], out m)) return null;
        }
        else
        {
            if (t.Length is not (1 or 2 or 4) || !Number(t, out h)) return null;
            if (t.Length == 4) (h, m) = (h / 100, h % 100);
        }
        if (h > 23 || m > 59) return null;

        var local = day.ToDateTime(new TimeOnly(h, m));
        return zone.IsInvalidTime(local) ? null : new DateTimeOffset(local, zone.GetUtcOffset(local));
    }

    private static bool Number(string s, out int value) =>
        int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out value);
}
