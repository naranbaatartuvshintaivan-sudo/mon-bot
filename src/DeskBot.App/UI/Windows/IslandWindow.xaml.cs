using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using DeskBot.App.Features.ControlCenter;
using DeskBot.App.Infrastructure;
using DeskBot.App.Infrastructure.Windows;
using DeskBot.App.Services;
using DeskBot.App.Services.Voice;
using DeskBot.Core.Geometry;
using DeskBot.Core.Input;
using DeskBot.Core.Island;
using DeskBot.Core.Reminders;
using DeskBot.Core.Settings;
using DeskBot.Core.Voice;
using Microsoft.Win32;
using static DeskBot.App.Infrastructure.Windows.NativeMethods;

namespace DeskBot.App.UI.Windows;

/// <summary>
/// The Dynamic Island: a transparent, borderless, topmost window at the top center of a monitor.
/// The decisions live in Core (IslandModeMachine, IslandPlacement, IslandVisibilityPolicy);
/// this class feeds them the cursor and the foreground window from one timer and applies the results.
/// Everything outside the pill is fully transparent, so clicks there reach the window below.
/// </summary>
public partial class IslandWindow : Window, IAgentStage
{
    /// <summary>Room for the glow and the easing overshoot.</summary>
    private static readonly IslandPadding Pad = new(Side: 28, Bottom: 30);
    private const double DragThreshold = 6;
    private static readonly TimeSpan GameCheckInterval = TimeSpan.FromSeconds(1.5);
    private static readonly TimeSpan HiddenTick = TimeSpan.FromMilliseconds(400);

    private readonly AppServices _svc;
    private AppSettings S => _svc.Settings;

    private readonly DispatcherTimer _tick = new(DispatcherPriority.Input) { Interval = IslandTick.Fast };
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly IslandModeMachine _machine = new();
    private readonly IslandVisibilityPolicy _visibility = new();
    private readonly ClickWatcher _leftClick = new(), _rightClick = new();
    private readonly GlobalHotkey _hotkey = new(0xB07), _voiceHotkey = new(0xB08);
    private readonly AlertQueue _alerts;

    private IntPtr _hwnd;
    private MonitorInfo? _monitor;
    /// <summary>Where the pill is, or will be when the running animation ends. Physical pixels.</summary>
    private IslandPlacementResult _target;
    private IslandMode _appliedMode = IslandMode.Collapsed;
    private ControlCenterView? _center;
    private int _animVersion;
    private Guid? _shownAlert;

    private bool _pressed, _dragging;
    private POINT _pressPoint;
    private RECT _pressWindow;
    private POINT _lastCursor = new(int.MinValue, int.MinValue);
    private DateTimeOffset _lastGameCheck = DateTimeOffset.MinValue;
    private IntPtr _lastForeground, _lastOtherApp, _returnFocus;
    private bool _tucked, _fullscreenHidden, _userHidden, _suspended;

    public event Action? ExitRequested;

    public IslandWindow(AppServices services)
    {
        _svc = services;
        _alerts = new AlertQueue(_svc.Reminders.Book);
        InitializeComponent();
        Face.Bind(S);
        Face.Expression = _svc.Brain.Machine.Current;

        _svc.Brain.ExpressionChanged += e =>
        {
            Face.Expression = e;
            _center?.OnExpression(e);
        };
        _svc.Media.Changed += UpdateMini;
        _svc.System.Updated += () => Face.PowerSaving = _svc.System.EnergySaver;
        _svc.Reminders.Fired += r =>
        {
            _alerts.Enqueue(r.Id);
            if (_machine.Mode != IslandMode.Alert) _shownAlert = null; // bring back an alert the user opened but did not answer
            SyncAlert();
        };
        _svc.Reminders.ListChanged += () =>
        {
            UpdateIndicators();
            if (_alerts.Refresh()) SyncAlert();
        };
        S.PropertyChanged += OnSettingsChanged;
        _svc.Voice.Stage = this;
        _svc.Voice.Changed += OnVoiceChanged;
        _svc.Voice.VoiceLevel += Face.SetVoiceLevel;
        _svc.Voice.KeyMissing += () => OpenTab("Voice");
        _svc.Voice.Problem += () => OpenTab("Voice");

        _tick.Tick += (_, _) => OnTick();
        _clock.Tick += (_, _) => UpdateClock();

        Header.MouseLeftButtonDown += Header_MouseLeftButtonDown;
        Header.MouseMove += Header_MouseMove;
        Header.MouseLeftButtonUp += Header_MouseLeftButtonUp;
        Header.LostMouseCapture += Header_LostMouseCapture;
        Header.MouseRightButtonUp += (_, e) => { BuildContextMenu().IsOpen = true; e.Handled = true; };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape && _machine.Escape() is not null) { Apply(); e.Handled = true; } };
        Deactivated += (_, _) => { if (_machine.OutsideClick(S.Pinned) is not null) Apply(); };
        DpiChanged += (_, _) => RelayoutSoon();
        _hotkey.Pressed += ToggleControlCenter;
        _voiceHotkey.Pressed += _svc.Voice.Toggle;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _hwnd = new WindowInteropHelper(this).Handle;
        AddExStyle(_hwnd, WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE); // not in Alt+Tab, never takes the focus by itself
        HwndSource.FromHwnd(_hwnd)?.AddHook(WndProc);
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        SystemEvents.SessionSwitch += OnSessionSwitch;

        ApplyAppearance();
        Apply(instant: true);
        if (ApplyHotkey() is { } hotkeyError) CrashLog.Write(hotkeyError);
        if (!_voiceHotkey.Register(_hwnd, S.VoiceHotkey)) CrashLog.Write(_voiceHotkey.LastError ?? "");
        UpdateMini();
        _tick.Start();
    }

    protected override void OnClosed(EventArgs e)
    {
        _tick.Stop();
        _clock.Stop();
        _hotkey.Dispose();
        _voiceHotkey.Dispose();
        SystemEvents.PowerModeChanged -= OnPowerModeChanged; // static events would keep the window alive
        SystemEvents.SessionSwitch -= OnSessionSwitch;
        S.PropertyChanged -= OnSettingsChanged;
        base.OnClosed(e);
    }

    // ═════════════════════ Public API (tray, panels, second launch) ═════════════════════

    public bool IsHiddenByUser => _userHidden;
    public bool IsExpanded => _machine.Mode == IslandMode.Expanded;

    public void ToggleControlCenter()
    {
        _svc.Voice.Stop();
        ShowIsland();
        _machine.Set(IsExpanded ? IslandMode.Collapsed : IslandMode.Expanded);
        Apply();
    }

    public void OpenTab(string tab)
    {
        OpenControlCenter();
        _center?.Select(tab);
    }

    public void OpenControlCenter()
    {
        _svc.Voice.Stop();
        ShowIsland();
        _machine.Set(IslandMode.Expanded);
        Apply();
    }

    public void ResetPosition()
    {
        S.OffsetX = 0;
        S.TopOffset = 0;
        S.MonitorDeviceName = "";
    }

    /// <summary>Moves to another monitor. The offsets start over, because they mean nothing on a different size.</summary>
    public void MoveToMonitor(string id)
    {
        S.OffsetX = 0;
        S.TopOffset = 0;
        S.MonitorDeviceName = id;
    }

    public void SetHiddenByUser(bool hidden)
    {
        if (!hidden) { ShowIsland(); return; }
        _userHidden = true;
        HideWindow();
    }

    /// <summary>Registers the hotkey again. Returns a message when that fails.</summary>
    public string? ApplyHotkey()
    {
        if (_hwnd == IntPtr.Zero) return null;
        return _hotkey.Register(_hwnd, S.Hotkey) ? null : _hotkey.LastError;
    }

    private void ShowIsland()
    {
        _userHidden = false;
        if (_fullscreenHidden) return;
        Visibility = Visibility.Visible;
        _tick.Interval = IslandTick.Fast;
        UpdateFacePaused();
        Relayout();
    }

    private void HideWindow()
    {
        _svc.Voice.Stop(); // never listen while nothing shows it
        if (_machine.Mode is not (IslandMode.Collapsed or IslandMode.Alert))
        {
            _machine.Set(IslandMode.Collapsed);
            Apply(instant: true);
        }
        Visibility = Visibility.Hidden;
        _tick.Interval = HiddenTick;
        UpdateFacePaused();
    }

    private void UpdateFacePaused() => Face.Paused = _userHidden || _fullscreenHidden || _tucked || _suspended;

    // ═════════════════════ Mode and animation ═════════════════════

    /// <summary>Makes the window match the mode machine.</summary>
    private void Apply(bool instant = false)
    {
        if (_hwnd == IntPtr.Zero || Monitors.Resolve(S.MonitorDeviceName) is not { } monitor) return;
        _monitor = monitor;
        var mode = _machine.Mode;
        var sizing = IslandSizing.From(S);
        _target = IslandPlacement.Place(monitor.Geometry, sizing.Size(mode), S.OffsetX, S.TopOffset, Pad);
        // The placement limits the pill to the monitor, so take the size from it.
        double w = _target.Island.Width / monitor.Scale, h = _target.Island.Height / monitor.Scale;

        if (mode != _appliedMode) SwitchContent(_appliedMode, mode);
        _appliedMode = mode;
        if (mode != IslandMode.Collapsed) SetTucked(false);

        AlertBar.Visibility = mode == IslandMode.Alert ? Visibility.Visible : Visibility.Collapsed;
        VoiceBar.Visibility = mode == IslandMode.Voice ? Visibility.Visible : Visibility.Collapsed;
        ExpandedActions.Visibility = mode == IslandMode.Expanded ? Visibility.Visible : Visibility.Collapsed;
        RightInfo.IsHitTestVisible = mode == IslandMode.Hover;
        UpdatePinGlyph();
        UpdateIndicators();
        ApplyCorner();

        // The window first covers both sizes, so the animation is not clipped, and shrinks to fit at the end.
        double fromW = Island.ActualWidth > 0 ? Island.ActualWidth : w, fromH = Island.ActualHeight > 0 ? Island.ActualHeight : h;
        PlaceWindow(Math.Max(fromW, w), Math.Max(fromH, h));

        var version = ++_animVersion;
        var grow = w * h >= fromW * fromH;
        instant |= MotionPreference.IsReduced(S);

        Animate(Island, WidthProperty, w, grow, instant);
        Animate(Island, HeightProperty, h, grow, instant, () =>
        {
            if (version != _animVersion || _dragging) return;
            PlaceWindow(w, h);
            if (_machine.Mode != IslandMode.Expanded) PanelHost.Visibility = Visibility.Collapsed;
        });
        Animate(Header, HeightProperty, sizing.HeaderHeight(mode), grow, instant);
        Animate(Face, WidthProperty, sizing.FaceWidth(mode), grow, instant);
        Animate(LeftInfo, OpacityProperty, mode == IslandMode.Collapsed ? 0 : 1, grow, instant);
        Animate(RightInfo, OpacityProperty, mode is IslandMode.Hover or IslandMode.Alert ? 1 : 0, grow, instant);
        Animate(PanelHost, OpacityProperty, mode == IslandMode.Expanded ? 1 : 0, grow, instant);
    }

    private void SwitchContent(IslandMode from, IslandMode to)
    {
        if (to == IslandMode.Expanded)
        {
            if (_center is null) PanelHost.Content = _center = new ControlCenterView(_svc, this);
            PanelHost.Visibility = Visibility.Visible;
            TakeFocus();
            _svc.System.SetFastMode(true);
            _center.OnShown();
        }
        else if (from == IslandMode.Expanded)
        {
            _svc.System.SetFastMode(false);
            _center?.OnHidden();
            GiveFocusBack();
        }

        if (to == IslandMode.Collapsed) _clock.Stop();
        else
        {
            UpdateClock();
            _clock.Start();
        }
    }

    private void TakeFocus()
    {
        var foreground = GetForegroundWindow();
        // A click can activate the Island before it expands; then the last window seen by the tick is the right one.
        _returnFocus = ForegroundProbe.IsOwn(foreground) ? _lastOtherApp : foreground;
        RemoveExStyle(_hwnd, WS_EX_NOACTIVATE);
        Activate();
    }

    /// <summary>Returns the focus only while the Island still has it; if the user clicked another window, it stays there.</summary>
    private void GiveFocusBack()
    {
        AddExStyle(_hwnd, WS_EX_NOACTIVATE);
        if (_returnFocus != IntPtr.Zero && GetForegroundWindow() == _hwnd) SetForegroundWindow(_returnFocus);
        _returnFocus = IntPtr.Zero;
    }

    private static void Animate(UIElement el, DependencyProperty dp, double to, bool grow, bool instant, Action? done = null)
    {
        if (instant)
        {
            el.BeginAnimation(dp, null);
            el.SetValue(dp, to);
            done?.Invoke();
            return;
        }
        var anim = new DoubleAnimation(to, TimeSpan.FromSeconds(grow ? IslandEasing.GrowSeconds : IslandEasing.ShrinkSeconds))
        {
            EasingFunction = grow
                ? new BackEase { Amplitude = IslandEasing.BackAmplitude, EasingMode = EasingMode.EaseOut }
                : new CubicEase { EasingMode = EasingMode.EaseOut },
        };
        if (done is not null) anim.Completed += (_, _) => done();
        el.BeginAnimation(dp, anim, HandoffBehavior.SnapshotAndReplace);
    }

    // ═════════════════════ Placement (monitors and DPI) ═════════════════════

    /// <summary>Sizes the window around a pill of the given size, centered on the target.</summary>
    private void PlaceWindow(double islandW, double islandH)
    {
        if (_monitor is not { } monitor) return;
        var width = (int)Math.Ceiling((islandW + Pad.Side * 2) * monitor.Scale);
        var height = (int)Math.Ceiling((islandH + Pad.Bottom) * monitor.Scale);
        SetWindowPos(_hwnd, HWND_TOPMOST, (int)Math.Round(_target.Island.MidX - width / 2.0), (int)_target.Island.Y,
            width, height, SWP_NOACTIVATE);
    }

    private void Relayout() => Apply(instant: true);

    private void RelayoutSoon()
    {
        if (!_dragging) Dispatcher.BeginInvoke(Relayout, DispatcherPriority.Background);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_GETMINMAXINFO)
        {
            // Windows limits a window to about the screen size, but the transparent padding may hang over the edge.
            // Not marked as handled: WPF reads the new limit too.
            var info = Marshal.PtrToStructure<MINMAXINFO>(lParam);
            info.ptMaxTrackSize = new POINT(short.MaxValue, short.MaxValue);
            Marshal.StructureToPtr(info, lParam, false);
        }
        else if (msg == WM_DISPLAYCHANGE) RelayoutSoon(); // resolution changed, or a monitor came or went
        else if (msg == WM_SETTINGCHANGE) Dispatcher.BeginInvoke(Face.RefreshMotion, DispatcherPriority.Background);
        return IntPtr.Zero;
    }

    private void ApplyAppearance()
    {
        var alpha = (byte)(255 * S.BackgroundOpacity);
        Island.Background = S.Background == IslandBackground.Translucent
            ? new SolidColorBrush(Color.FromArgb((byte)(alpha * 0.78), 0x12, 0x16, 0x1E))
            : new SolidColorBrush(Color.FromArgb(alpha, 0x05, 0x06, 0x08));
        ApplyCorner();
    }

    private void ApplyCorner()
    {
        var attached = S.TopOffset < 0.5;
        var r = S.CornerRadius + (_machine.Mode == IslandMode.Expanded ? 8 : 0);
        Island.CornerRadius = attached ? new CornerRadius(0, 0, r, r) : new CornerRadius(r);
        Island.BorderThickness = attached ? new Thickness(1, 0, 1, 1) : new Thickness(1);
    }

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(AppSettings.IslandWidth) or nameof(AppSettings.IslandHeight) or nameof(AppSettings.HoverWidth)
                or nameof(AppSettings.PanelWidth) or nameof(AppSettings.PanelHeight)
                or nameof(AppSettings.TopOffset) or nameof(AppSettings.OffsetX) or nameof(AppSettings.MonitorDeviceName):
                if (!_dragging) Relayout();
                break;
            case nameof(AppSettings.CornerRadius) or nameof(AppSettings.BackgroundOpacity) or nameof(AppSettings.Background):
                ApplyAppearance();
                break;
            case nameof(AppSettings.Pinned):
                UpdatePinGlyph();
                break;
        }
    }

    // ═════════════════════ Tick: cursor, hover, tuck, game mode ═════════════════════

    private void OnTick()
    {
        var now = DateTimeOffset.Now;
        if (now - _lastGameCheck > GameCheckInterval)
        {
            _lastGameCheck = now;
            CheckFullscreen();
        }
        if (_fullscreenHidden || _userHidden || _monitor is not { } monitor || !GetCursorPos(out var p)) return;

        if (p.X != _lastCursor.X || p.Y != _lastCursor.Y)
        {
            _lastCursor = p;
            if (!_tucked) Face.SetCursorScreen(p.X, p.Y);
            _center?.OnCursor(p.X, p.Y);
        }
        if (_pressed) return; // the drag owns the window

        var cursor = new Vec2(p.X, p.Y);
        var foreground = GetForegroundWindow();
        if (foreground != _lastForeground)
        {
            _lastForeground = foreground;
            if (!ForegroundProbe.IsOwn(foreground)) _lastOtherApp = foreground;
            // Another topmost window may have covered the Island.
            SetWindowPos(_hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        }

        var visibility = IslandVisibilityPolicy.ModeOf(S);
        _visibility.Update(now, visibility, _machine.Mode, S.Pinned, cursor, _target.Island,
            visibility == IslandVisibility.SmartDodge ? ForegroundProbe.Read(monitor) : null, monitor.Scale);
        SetTucked(_visibility.IsTucked);

        var inside = !_tucked && _target.Island.Contains(cursor, 2 * monitor.Scale);
        _machine.Pointer(inside, now, TimeSpan.FromMilliseconds(S.HoverDelayMs), TimeSpan.FromMilliseconds(S.AutoCollapseMs));
        // An open drop-down captures the mouse and can reach outside the pill.
        var busy = Keyboard.FocusedElement is TextBox or PasswordBox || Mouse.Captured is not null;
        if (_machine.Tick(now, S.Pinned, busy) is not null) Apply();

        WatchClicks(p, inside);

        var interval = IslandTick.Interval(_machine.Mode, cursor, _target.Island, monitor.Scale);
        if (_tick.Interval != interval) _tick.Interval = interval;
    }

    /// <summary>Glances at clicks elsewhere. Polled, so DeskBot needs no global mouse hook.</summary>
    private void WatchClicks(POINT p, bool inside)
    {
        if (!S.ReactToGlobalClicks) return;
        if ((Poll(_leftClick, VK_LBUTTON) | Poll(_rightClick, VK_RBUTTON)) && !inside && !_tucked) Face.Glance(p.X, p.Y);

        static bool Poll(ClickWatcher watcher, int button)
        {
            var state = GetAsyncKeyState(button);
            return watcher.Update((state & 0x8000) != 0, (state & 1) != 0);
        }
    }

    private void CheckFullscreen()
    {
        if (_monitor is null) return;
        var fullscreen = S.GameModeAutoHide && !_svc.Voice.IsActive && ForegroundProbe.IsFullscreen(_monitor);
        if (fullscreen == _fullscreenHidden) return;
        _fullscreenHidden = fullscreen;
        if (fullscreen) HideWindow();
        else if (!_userHidden)
        {
            ShowIsland();
            if (_alerts.Current is not null) ShowAlert(); // a reminder that came due meanwhile
        }
    }

    /// <summary>Slides the pill up until only a thin strip is left. The strip lets clicks through.</summary>
    private void SetTucked(bool tucked)
    {
        if (tucked == _tucked) return;
        _tucked = tucked;
        if (tucked) AddExStyle(_hwnd, WS_EX_TRANSPARENT); else RemoveExStyle(_hwnd, WS_EX_TRANSPARENT);
        var to = tucked ? -(S.IslandHeight - IslandVisibilityPolicy.Peek) : 0;
        var seconds = MotionPreference.IsReduced(S) ? 0 : IslandEasing.SlideSeconds;
        IslandShift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(to, TimeSpan.FromSeconds(seconds))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        });
        UpdateFacePaused();
    }

    // ═════════════════════ Sleep and lock ═════════════════════

    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode != PowerModes.StatusChange) Dispatcher.BeginInvoke(() => SetSuspended(e.Mode == PowerModes.Suspend));
    }

    private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
    {
        if (e.Reason is SessionSwitchReason.SessionLock or SessionSwitchReason.SessionUnlock)
            Dispatcher.BeginInvoke(() => SetSuspended(e.Reason == SessionSwitchReason.SessionLock));
    }

    /// <summary>Nobody can see the Island: stop drawing and polling. Reminders keep their own timer.</summary>
    private void SetSuspended(bool suspended)
    {
        if (suspended == _suspended) return;
        _suspended = suspended;
        UpdateFacePaused();
        if (suspended)
        {
            _svc.Voice.Stop();
            _tick.Stop();
            return;
        }
        _tick.Start();
        Relayout(); // monitors may have changed while the PC slept
        _svc.Reminders.Check();
    }

    // ═════════════════════ Click and drag ═════════════════════

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (!GetCursorPos(out _pressPoint) || !GetWindowRect(_hwnd, out _pressWindow)) return;
        _pressed = Header.CaptureMouse();
    }

    private void Header_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_pressed || S.LockPosition || !GetCursorPos(out var p)) return;
        int dx = p.X - _pressPoint.X, dy = p.Y - _pressPoint.Y;
        if (!_dragging && Math.Max(Math.Abs(dx), Math.Abs(dy)) < DragThreshold * (_monitor?.Scale ?? 1)) return;
        _dragging = true;
        SetWindowPos(_hwnd, IntPtr.Zero, _pressWindow.Left + dx, _pressWindow.Top + dy, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
    }

    private void Header_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        var clicked = _pressed && !_dragging;
        Header.ReleaseMouseCapture(); // ends a drag through LostMouseCapture
        if (clicked) OnFaceClick();
    }

    private void Header_LostMouseCapture(object sender, MouseEventArgs e)
    {
        var dragged = _dragging;
        if (dragged) SaveDraggedPosition();
        _pressed = _dragging = false;
        if (dragged) Relayout();
    }

    private void OnFaceClick()
    {
        Face.Pulse();
        _svc.Brain.Click();
        if (_svc.Voice.IsActive) { _svc.Voice.Stop(); return; }
        if (_machine.Mode == IslandMode.Alert) { OpenTab("Reminders"); return; }
        _machine.Click();
        Apply();
    }

    private void SaveDraggedPosition()
    {
        if (!GetWindowRect(_hwnd, out var r)) return;
        var top = new Vec2((r.Left + r.Right) / 2.0, r.Top);
        if (Monitors.FromPoint((int)top.X, r.Top + 4) is not { } monitor) return;
        var (offsetX, topOffset) = IslandPlacement.Snap(monitor.Geometry, top);
        S.MonitorDeviceName = monitor.Id;
        S.OffsetX = offsetX;
        S.TopOffset = Math.Max(0, topOffset);
    }

    private ContextMenu BuildContextMenu()
    {
        var menu = new ContextMenu();
        void Add(string header, Action action, bool? isChecked = null)
        {
            // An own TextBlock: the app-wide style would write white text on the system's light menu.
            var text = new TextBlock { Text = header, Foreground = SystemColors.MenuTextBrush };
            var item = new MenuItem { Header = text, IsChecked = isChecked ?? false };
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }
        Add(IsExpanded ? "Close Control Center" : "Open Control Center", ToggleControlCenter);
        Add("Pin Control Center", () => S.Pinned = !S.Pinned, S.Pinned);
        Add("Lock Position", () => S.LockPosition = !S.LockPosition, S.LockPosition);
        Add("Reset Position", ResetPosition);
        Add("Hide DeskBot", () => SetHiddenByUser(true));
        menu.Items.Add(new Separator());
        Add("Quit DeskBot", () => ExitRequested?.Invoke());
        return menu;
    }

    private void PinButton_Click(object sender, RoutedEventArgs e) => S.Pinned = !S.Pinned;
    private void CloseButton_Click(object sender, RoutedEventArgs e) { _machine.Escape(); Apply(); }
    private async void MiniPlay_Click(object sender, RoutedEventArgs e) => await _svc.Media.PlayPauseAsync();

    private void UpdatePinGlyph()
    {
        PinButton.Content = S.Pinned ? "" : "";
        PinButton.Foreground = S.Pinned ? (Brush)FindResource("AccentBrush") : (Brush)FindResource("TextPrimary");
    }

    // ═════════════════════ Content ═════════════════════

    private void UpdateClock()
    {
        var now = DateTime.Now;
        ClockText.Text = now.ToString("HH:mm");
        DateText.Text = now.ToString("ddd d");
    }

    private void UpdateMini()
    {
        var m = _svc.Media.Current;
        if (m is null)
        {
            MiniTitle.Text = _svc.Media.Available ? "Nothing playing" : "Media unavailable";
            MiniTitle.Foreground = (Brush)FindResource("TextSecondary");
            MiniArt.Source = null;
            MiniArtBorder.Visibility = MiniPlay.Visibility = Visibility.Collapsed;
            MiniPlay.IsEnabled = false;
            MiniPlay.Content = "";
        }
        else
        {
            MiniTitle.Text = string.IsNullOrEmpty(m.Artist) ? m.Title : $"{m.Title} · {m.Artist}";
            MiniTitle.Foreground = (Brush)FindResource("TextPrimary");
            MiniArt.Source = m.Art;
            MiniArtBorder.Visibility = MiniPlay.Visibility = Visibility.Visible;
            MiniPlay.IsEnabled = m.CanPlayPause;
            MiniPlay.Content = m.IsPlaying ? "" : "";
        }
        UpdateIndicators();
    }

    private void UpdateIndicators()
    {
        var collapsed = _machine.Mode == IslandMode.Collapsed;
        MusicGlyph.Visibility = collapsed && _svc.Media.Current is { IsPlaying: true } ? Visibility.Visible : Visibility.Collapsed;
        var now = DateTimeOffset.Now;
        var next = _svc.Reminders.Book.NextUpcoming(now);
        var soon = next is not null && next.DueAt - now <= ReminderService.ApproachWindow;
        ReminderDot.Visibility = collapsed && (soon || _svc.Reminders.Book.HasFiredPending) ? Visibility.Visible : Visibility.Collapsed;
    }

    // ═════════════════════ Voice ═════════════════════

    private void OnVoiceChanged()
    {
        var voice = _svc.Voice;
        if (!voice.IsActive)
        {
            _machine.FinishVoice();
            Apply();
            if (_alerts.Current is not null && !_fullscreenHidden && !_userHidden) ShowAlert(); // came due meanwhile
            return;
        }
        VoiceTitle.Text = voice.Phase switch
        {
            VoicePhase.Connecting => "Холбогдож байна…",
            VoicePhase.Speaking => "MON BOT",
            VoicePhase.Working => "Ажиллаж байна",
            VoicePhase.Asking => "Зөвшөөрөх үү?",
            _ => "Сонсож байна…",
        };
        VoiceLine.Text = voice.Line.Length <= 110 || voice.Phase == VoicePhase.Asking ? voice.Line : "…" + voice.Line[^110..];
        VoiceLine.ToolTip = voice.Line;
        VoiceAllow.Visibility = voice.Phase == VoicePhase.Asking ? Visibility.Visible : Visibility.Collapsed;
        VoiceStop.Content = voice.Phase == VoicePhase.Asking ? "Үгүй" : "Зогсоох";
        if (_machine.Mode == IslandMode.Voice) return;
        _fullscreenHidden = false; // the microphone is open, so the Island must be visible
        ShowIsland();
        _machine.StartVoice();
        Apply();
    }

    private void VoiceAllow_Click(object sender, RoutedEventArgs e) => _svc.Voice.Answer(true);

    private void VoiceStop_Click(object sender, RoutedEventArgs e)
    {
        if (_svc.Voice.Phase == VoicePhase.Asking) _svc.Voice.Answer(false);
        else _svc.Voice.Stop();
    }

    void IAgentStage.HideFromCapture(bool hide) =>
        SetWindowDisplayAffinity(_hwnd, hide ? WDA_EXCLUDEFROMCAPTURE : WDA_NONE);

    void IAgentStage.ClickThrough(bool on)
    {
        if (on) AddExStyle(_hwnd, WS_EX_TRANSPARENT);
        else if (!_tucked) RemoveExStyle(_hwnd, WS_EX_TRANSPARENT);
    }

    // ═════════════════════ Reminder alerts ═════════════════════

    /// <summary>Makes the alert bar match the queue: shows the next alert, or closes the bar when none is left.</summary>
    private void SyncAlert()
    {
        var alert = _alerts.Current;
        if (alert?.Id == _shownAlert) return;
        _shownAlert = alert?.Id;
        if (alert is null)
        {
            _machine.FinishAlert();
            Apply();
            return;
        }
        AlertTitle.Text = alert.Title;
        AlertTime.Text = "Reminder · " + alert.DueAt.ToLocalTime().ToString("HH:mm");
        if (!_fullscreenHidden) ShowAlert(); // during a game it waits until the game ends
    }

    private void ShowAlert()
    {
        if (_svc.Voice.IsActive) return; // shown when the conversation ends
        ShowIsland();
        _machine.ShowAlert();
        Apply();
    }

    // Both change the book, which raises ListChanged, and that moves the queue on.
    private void AlertSnooze_Click(object sender, RoutedEventArgs e)
    {
        if (_alerts.Current is { } r) _svc.Reminders.Snooze(r.Id, TimeSpan.FromMinutes(5));
    }

    private void AlertDone_Click(object sender, RoutedEventArgs e)
    {
        if (_alerts.Current is { } r) _svc.Reminders.Complete(r.Id);
    }
}
