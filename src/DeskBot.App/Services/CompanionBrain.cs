using System;
using System.ComponentModel;
using System.Windows.Threading;
using DeskBot.App.Infrastructure.Windows;
using DeskBot.Core.Companion;
using DeskBot.Core.Expressions;
using DeskBot.Core.Monitoring;
using DeskBot.Core.Reminders;
using DeskBot.Core.Settings;

namespace DeskBot.App.Services;

/// <summary>
/// Automation rules — system event-уудыг expression болгон хөрвүүлнэ. Ярихгүй, текст шидэхгүй:
/// зөвхөн нүдээр л хариу үйлдэл үзүүлнэ.
///  • Spotify/media тоглоход → Music
///  • Reminder ойртоход → Reminder (богино), хугацаа болоход → Reminder (Done/Snooze хүртэл)
///  • Battery ≤ 15% → LowBattery
///  • 5 мин хөдөлгөөнгүй → Sleepy
///  • Robot дээр click → Surprised
/// </summary>
public sealed class CompanionBrain : IDisposable
{
    private readonly AppSettings _settings;
    private readonly MediaService _media;
    private readonly ReminderService _reminders;
    private readonly SystemMonitorService _system;
    private readonly DispatcherTimer _tick = new(DispatcherPriority.Background) { Interval = CompanionReactions.TickInterval };
    private int _idleCounter;

    private readonly CompanionReactions _reactions;

    public ExpressionStateMachine Machine { get; } = new();

    public event Action<Expression>? ExpressionChanged;

    public CompanionBrain(AppSettings settings, MediaService media, ReminderService reminders, SystemMonitorService system)
    {
        _settings = settings;
        _media = media;
        _reminders = reminders;
        _system = system;
        _reactions = new CompanionReactions(Machine);

        Machine.Changed += e => ExpressionChanged?.Invoke(e);
        Machine.SetBaseMood(settings.BaseMood, Now);

        _settings.PropertyChanged += OnSettingsChanged;
        _media.Changed += OnMediaChanged;
        _reminders.Fired += OnReminderFired;
        _reminders.Approaching += _ => _reactions.ReminderApproaching(Now);
        _reminders.ListChanged += SyncReminderLayer;
        _system.Updated += OnSystemUpdated;
        _tick.Tick += (_, _) => OnTick();
    }

    private static DateTimeOffset Now => DateTimeOffset.Now;

    public void Start() => _tick.Start();

    public void Click() => _reactions.Click(Now);

    public void Preview(Expression e) => _reactions.Preview(e, Now);

    /// <summary>The face of the voice session; null when it ends.</summary>
    public void Voice(Expression? e) => _reactions.Voice(e, Now);

    public void ReportError() => _reactions.Error(Now);

#if DEBUG
    // Tray simulations. The next real sample (3 s for idle, 30 s for the battery) undoes them.
    public void SimulateIdle() => _reactions.Idle(TimeSpan.FromMinutes(10), true, Now);
    public void SimulateLowBattery() => _reactions.Battery(new BatteryState(true, 10, false), Now);
#endif

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AppSettings.BaseMood))
            Machine.SetBaseMood(_settings.BaseMood, Now);
    }

    private void OnMediaChanged() => _reactions.Music(_media.Current is { IsPlaying: true }, Now);

    private void OnReminderFired(Reminder r) => _reactions.ReminderFired(Now);

    private void SyncReminderLayer() => _reactions.SyncReminders(_reminders.Book.HasFiredPending, Now);

    private void OnSystemUpdated() =>
        _reactions.Battery(new BatteryState(_system.HasBattery, _system.BatteryPercent, _system.OnAcPower), Now);

    private void OnTick()
    {
        _reactions.Tick(cursorNear: false, Now); // the cursor reaction is connected in W3

        // Idle шалгалт ~3с тутам
        if (++_idleCounter < 20) return;
        _idleCounter = 0;
        _reactions.Idle(NativeMethods.IdleTime(), _settings.SleepWhenIdle, Now);
    }

    public void Dispose()
    {
        _tick.Stop();
        _settings.PropertyChanged -= OnSettingsChanged;
    }
}
