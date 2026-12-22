using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using DeskBot.App.Infrastructure;
using DeskBot.App.Infrastructure.Windows;
using DeskBot.App.Services.Voice;
using DeskBot.App.UI.Controls;
using DeskBot.App.UI.Windows;
using DeskBot.Core.Expressions;
using DeskBot.Core.Settings;

namespace DeskBot.App.Services;

/// <summary>System tray icon — app-ийг ямар ч үед цэвэрхэн хаах, нуух, тохируулах.</summary>
public sealed class TrayService : IDisposable
{
    private readonly NotifyIcon _icon;
    private readonly IslandWindow _window;
    private readonly AppSettings _settings;
    private readonly CompanionBrain _brain;
    private readonly ReminderService _reminders;
    private readonly VoiceService _voice;
    private readonly UpdateService _updates;
    private readonly Icon _iconImage;

    public event Action? ExitRequested;

    public TrayService(IslandWindow window, AppSettings settings, CompanionBrain brain, ReminderService reminders, VoiceService voice, UpdateService updates)
    {
        _updates = updates;
        _voice = voice;
        _brain = brain;
        _reminders = reminders;
        _window = window;
        _settings = settings;
        _iconImage = DrawIcon();
        _icon = new NotifyIcon { Icon = _iconImage, Text = "DeskBot", Visible = false };
        _icon.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) _window.ToggleControlCenter(); };
        _icon.ContextMenuStrip = new ContextMenuStrip();
        _icon.ContextMenuStrip.Opening += (_, e) => { BuildMenu(); e.Cancel = false; }; // хоосон menu-г WinForms cancel хийдэг
    }

    public void Show() => _icon.Visible = true;

    private void BuildMenu()
    {
        var items = _icon.ContextMenuStrip!.Items;
        items.Clear();
        items.Add(_window.IsHiddenByUser ? "Show DeskBot" : "Hide DeskBot", null, (_, _) => _window.SetHiddenByUser(!_window.IsHiddenByUser));
        items.Add($"{(_window.IsExpanded ? "Close" : "Open")} Control Center  ({_settings.Hotkey})", null, (_, _) => _window.ToggleControlCenter());
        items.Add($"{(_voice.IsActive ? "Stop talking" : "Talk")}  ({_settings.VoiceHotkey})", null, (_, _) => _voice.Toggle());
        items.Add(new ToolStripSeparator());

        items.Add(Item("Pin Control Center", _settings.Pinned, () => _settings.Pinned = !_settings.Pinned));
        items.Add(Item("Smart Dodge", _settings.SmartDodge, () => _settings.SmartDodge = !_settings.SmartDodge));
        items.Add(Item("Auto-hide", _settings.AutoHide, () => _settings.AutoHide = !_settings.AutoHide));
        items.Add(Item("Lock Position", _settings.LockPosition, () => _settings.LockPosition = !_settings.LockPosition));
        items.Add(Item("Reduced Motion", _settings.ReducedMotion, () => _settings.ReducedMotion = !_settings.ReducedMotion));
        items.Add(DisplayMenu());
        items.Add("Reset Position", null, (_, _) => _window.ResetPosition());
        items.Add(new ToolStripSeparator());

        items.Add(Menu("Mood", new[] { Expression.Idle, Expression.Happy, Expression.Excited, Expression.Sad, Expression.Confused, Expression.Sleepy },
            e => _settings.BaseMood == e, e => _settings.BaseMood = e));
        items.Add(Menu("Theme", Enum.GetValues<FaceTheme>(), t => _settings.Theme == t, t => _settings.Theme = t));
        items.Add(Menu("Expression", Enum.GetValues<Expression>(), e => _brain.Machine.Current == e, _brain.Preview));
#if DEBUG
        items.Add(SimulateMenu());
#endif
        items.Add("Settings", null, (_, _) => _window.OpenTab("Settings"));
        items.Add(new ToolStripSeparator());
        if (_updates.NewVersion is { } version)
            items.Add($"Restart to update to {version}", null, (_, _) => _updates.RequestRestart());
        items.Add("Quit DeskBot", null, (_, _) => ExitRequested?.Invoke());
    }

    private static ToolStripMenuItem Item(string text, bool isChecked, Action click) =>
        new(text, null, (_, _) => click()) { Checked = isChecked };

    private static ToolStripMenuItem Menu<T>(string title, IEnumerable<T> values, Func<T, bool> isCurrent, Action<T> pick)
    {
        var menu = new ToolStripMenuItem(title);
        foreach (var v in values) menu.DropDownItems.Add(Item(v!.ToString()!, isCurrent(v), () => pick(v)));
        return menu;
    }

    private ToolStripMenuItem DisplayMenu()
    {
        var menu = new ToolStripMenuItem("Display");
        var saved = _settings.MonitorDeviceName;
        menu.DropDownItems.Add(Item("Main Display", saved.Length == 0, () => _window.MoveToMonitor("")));
        menu.DropDownItems.Add(new ToolStripSeparator());
        foreach (var m in Monitors.All())
            menu.DropDownItems.Add(Item(m.DisplayLabel, saved == m.Id || saved == m.DeviceName, () => _window.MoveToMonitor(m.Id)));
        return menu;
    }

#if DEBUG
    private ToolStripMenuItem SimulateMenu()
    {
        var menu = new ToolStripMenuItem("Simulate (debug)");
        menu.DropDownItems.Add("Idle for 10 minutes", null, (_, _) => _brain.SimulateIdle());
        menu.DropDownItems.Add("Low battery", null, (_, _) => _brain.SimulateLowBattery());
        menu.DropDownItems.Add("Reminder alert", null, async (_, _) =>
        {
            _reminders.Add("Test reminder", DateTimeOffset.Now.AddSeconds(1)); // must lie in the future
            await Task.Delay(1500);
            _reminders.Check();
        });
        menu.DropDownItems.Add("Export face sheet", null, (_, _) => FaceSheetExporter.Export(Path.Combine(AppPaths.LogDir, "face-sheet")));
        return menu;
    }
#endif

    /// <summary>Tray icon-ийг code-оор зурна — хар pill дээр 2 cyan нүд.</summary>
    private static Icon DrawIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            using var bg = new SolidBrush(Color.FromArgb(255, 8, 10, 14));
            using var path = RoundRect(new RectangleF(1, 5, 30, 22), 9);
            g.FillPath(bg, path);
            using var eye = new SolidBrush(Color.FromArgb(255, 0x33, 0xE1, 0xFF));
            using var l = RoundRect(new RectangleF(8, 10, 6, 12), 3);
            using var r = RoundRect(new RectangleF(18, 10, 6, 12), 3);
            g.FillPath(eye, l);
            g.FillPath(eye, r);
        }
        return Icon.FromHandle(bmp.GetHicon());
    }

    private static GraphicsPath RoundRect(RectangleF r, float radius)
    {
        var d = radius * 2;
        var p = new GraphicsPath();
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public void Dispose()
    {
        _icon.Visible = false; // tray-д "сүнс" icon үлдээхгүй
        _icon.Dispose();
        _iconImage.Dispose();
    }
}
