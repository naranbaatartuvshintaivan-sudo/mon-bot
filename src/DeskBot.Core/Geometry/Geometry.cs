namespace DeskBot.Core.Geometry;

/// <summary>A point or vector. Y grows downward, as in WPF and Win32.</summary>
public readonly record struct Vec2(double X, double Y)
{
    public static readonly Vec2 Zero = new(0, 0);

    public double Length => Math.Sqrt(X * X + Y * Y);

    public static Vec2 operator +(Vec2 a, Vec2 b) => new(a.X + b.X, a.Y + b.Y);
    public static Vec2 operator -(Vec2 a, Vec2 b) => new(a.X - b.X, a.Y - b.Y);
    public static Vec2 operator *(Vec2 a, double k) => new(a.X * k, a.Y * k);
}

public readonly record struct SizeD(double Width, double Height);

/// <summary>A rectangle with a top-left origin. The unit (DIP or physical pixel) is up to the caller.</summary>
public readonly record struct RectD(double X, double Y, double Width, double Height)
{
    public double Right => X + Width;
    public double Bottom => Y + Height;
    public double MidX => X + Width / 2;

    public bool Contains(Vec2 p, double margin = 0) =>
        p.X >= X - margin && p.X <= Right + margin && p.Y >= Y - margin && p.Y <= Bottom + margin;

    public bool Covers(RectD other, double tolerance = 0) =>
        X <= other.X + tolerance && Y <= other.Y + tolerance &&
        Right >= other.Right - tolerance && Bottom >= other.Bottom - tolerance;

    public bool Overlaps(RectD other) =>
        X < other.Right && Right > other.X && Y < other.Bottom && Bottom > other.Y;
}
