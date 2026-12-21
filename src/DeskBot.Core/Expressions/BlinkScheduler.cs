namespace DeskBot.Core.Expressions;

/// <summary>Port of BlinkScheduler.swift. <see cref="Update"/> runs once per frame.</summary>
public sealed class BlinkScheduler
{
    public const double Duration = 0.16;
    public const double DoubleBlinkChance = 0.12;
    public const double DoubleBlinkDelay = 0.18;
    public const double MinInterval = 2.4;
    public const double IntervalSpread = 3.6;
    public const double SleepyMultiplier = 1.8;

    private double _blinkStart = -1;

    /// <summary>1 = open.</summary>
    public double Openness { get; private set; } = 1;
    public double NextBlink { get; private set; } = 1.5;
    public bool IsBlinking => _blinkStart >= 0;

    /// <summary>Faces whose eyes are replaced by an overlay never blink.</summary>
    public static bool CanBlink(Expression e) =>
        e is not (Expression.Processing or Expression.Error or Expression.Listening);

    public static double Interval(double r1, double r2, bool sleepy, double frequency) =>
        r1 < DoubleBlinkChance
            ? DoubleBlinkDelay
            : (MinInterval + r2 * IntervalSpread) * (sleepy ? SleepyMultiplier : 1) / frequency;

    public void Update(double time, bool canBlink, bool sleepy, double frequency, Func<double> random)
    {
        if (_blinkStart < 0 && canBlink && time >= NextBlink) _blinkStart = time;
        Openness = 1;
        if (_blinkStart < 0) return;

        var phase = (time - _blinkStart) / Duration;
        if (phase >= 1)
        {
            _blinkStart = -1;
            var r1 = random();
            var r2 = r1 < DoubleBlinkChance ? 0 : random();
            NextBlink = time + Interval(r1, r2, sleepy, frequency);
        }
        else
        {
            Openness = EyeMath.BlinkOpenness(phase);
        }
    }

    public void Trigger(double time) => _blinkStart = time;

    /// <summary>Moves the next blink earlier, never later.</summary>
    public void PullForward(double time) => NextBlink = Math.Min(NextBlink, time);
}
