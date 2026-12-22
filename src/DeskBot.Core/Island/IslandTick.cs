using DeskBot.Core.Geometry;

namespace DeskBot.Core.Island;

/// <summary>How often the app polls the cursor. Port of adaptTickRate (IslandController.swift).</summary>
public static class IslandTick
{
    public static readonly TimeSpan Fast = TimeSpan.FromSeconds(1.0 / 30);
    public static readonly TimeSpan Slow = TimeSpan.FromSeconds(1.0 / 10);
    /// <summary>DIPs around the pill inside which hovering must react quickly.</summary>
    public const double NearDistance = 300;

    /// <param name="scale">Size of one DIP in the unit of the cursor and the rectangle.</param>
    public static TimeSpan Interval(IslandMode mode, Vec2 cursor, RectD island, double scale) =>
        mode == IslandMode.Collapsed && !island.Contains(cursor, NearDistance * scale) ? Slow : Fast;
}
