using DeskBot.Core.Activity;
using DeskBot.Core.Expressions;
using DeskBot.Core.Monitoring;

namespace DeskBot.Core.Companion;

/// <summary>
/// Turns events into expression layers. Port of CompanionBrain.swift without its timers and system calls.
/// The caller passes the time and calls <see cref="Tick"/> every <see cref="TickInterval"/>.
/// </summary>
public sealed class CompanionReactions(ExpressionStateMachine machine)
{
    public static readonly TimeSpan TickInterval = TimeSpan.FromMilliseconds(150);
    public static readonly TimeSpan IdleSleep = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan CursorHold = TimeSpan.FromSeconds(1.5);
    public static readonly TimeSpan PreviewDuration = TimeSpan.FromSeconds(3);
    public static readonly TimeSpan ClickDuration = TimeSpan.FromMilliseconds(450);
    public static readonly TimeSpan ApproachingDuration = TimeSpan.FromSeconds(3);
    public static readonly TimeSpan ErrorDuration = TimeSpan.FromSeconds(4);
    /// <summary>Keeps the loading face visible when an app opens almost at once.</summary>
    public static readonly TimeSpan BusyMinimum = TimeSpan.FromSeconds(0.8);

    private DateTimeOffset? _busySince;

    public void Click(DateTimeOffset now) =>
        machine.Set(ExpressionSource.UserClick, Expression.Surprised, now, ClickDuration);

    public void Preview(Expression e, DateTimeOffset now) =>
        machine.Set(ExpressionSource.Preview, e, now, PreviewDuration);

    /// <summary>Windows-only: shown after an unhandled error.</summary>
    public void Error(DateTimeOffset now) =>
        machine.Set(ExpressionSource.Error, Expression.Error, now, ErrorDuration);

    public void ReminderApproaching(DateTimeOffset now) =>
        machine.Set(ExpressionSource.ActiveTask, Expression.Reminder, now, ApproachingDuration);

    public void ReminderFired(DateTimeOffset now) =>
        machine.Set(ExpressionSource.Reminder, Expression.Reminder, now);

    public void SyncReminders(bool hasFiredPending, DateTimeOffset now)
    {
        if (!hasFiredPending) machine.Clear(ExpressionSource.Reminder, now);
    }

    public void Music(bool playing, DateTimeOffset now) =>
        SetOrClear(ExpressionSource.Music, Expression.Music, playing, now);

    public void Battery(BatteryState battery, DateTimeOffset now) =>
        SetOrClear(ExpressionSource.SystemStatus, Expression.LowBattery, battery.IsLow, now);

    public void Idle(TimeSpan idle, bool sleepEnabled, DateTimeOffset now) =>
        SetOrClear(ExpressionSource.Ambient, Expression.Sleepy, sleepEnabled && idle > IdleSleep, now);

    public void Copied(DateTimeOffset now) =>
        machine.Set(ExpressionSource.UserAction, Expression.Copied, now, ClipboardPolicy.CheckDuration);

    /// <summary>The face of a voice session. Null ends it.</summary>
    public void Voice(Expression? e, DateTimeOffset now) =>
        SetOrClear(ExpressionSource.Voice, e ?? Expression.Idle, e is not null, now);

    /// <summary>An app is starting or a file is downloading.</summary>
    public void Busy(bool on, DateTimeOffset now)
    {
        if (on)
        {
            _busySince = now;
            machine.Set(ExpressionSource.ActiveTask, Expression.Processing, now);
            return;
        }
        var left = _busySince is { } since ? BusyMinimum - (now - since) : TimeSpan.Zero;
        _busySince = null;
        if (left > TimeSpan.Zero) machine.Set(ExpressionSource.ActiveTask, Expression.Processing, now, left);
        else machine.Clear(ExpressionSource.ActiveTask, now);
    }

    public void Tick(bool cursorNear, DateTimeOffset now)
    {
        if (cursorNear) machine.Set(ExpressionSource.Cursor, Expression.Happy, now, CursorHold);
        machine.Tick(now);
    }

    private void SetOrClear(ExpressionSource source, Expression e, bool on, DateTimeOffset now)
    {
        if (on) machine.Set(source, e, now);
        else machine.Clear(source, now);
    }
}
