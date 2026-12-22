using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DeskBot.App.Features.ControlCenter;
using DeskBot.App.Infrastructure;
using DeskBot.App.Infrastructure.Windows;
using DeskBot.App.Services;
using DeskBot.App.UI;
using DeskBot.App.UI.Windows;
using DeskBot.Core.Input;
using DeskBot.Core.Settings;

namespace DeskBot.App.Features.Settings;

/// <summary>Island, behavior, privacy тохиргоо. Бүгд real-time, debounce-тэй хадгалагдана.</summary>
public sealed class SettingsPanel : UserControl, IFeaturePanel
{
    private readonly AppServices _svc;
    private readonly IslandWindow _window;
    private AppSettings S => _svc.Settings;
    private readonly ComboBox _monitors = new() { MinWidth = 260 };
    private readonly ComboBox _background = new() { Width = 140 };
    private readonly TextBox _hotkey = new() { Width = 150 };
    private readonly TextBlock _hotkeyStatus = Ui.Caption("");
    private readonly TextBlock _updateStatus = Ui.Caption("");
    private readonly Button _updateButton;

    public SettingsPanel(AppServices svc, IslandWindow window)
    {
        _svc = svc;
        _window = window;
        _updateButton = Ui.Button("", UpdateClicked);

        var root = new Grid();
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        // ── Island ──
        _background.ItemsSource = Enum.GetValues<IslandBackground>();
        _background.SelectedItem = S.Background;
        _background.SelectionChanged += (_, _) => { if (_background.SelectedItem is IslandBackground b) S.Background = b; };

        _monitors.SelectionChanged += (_, _) =>
        {
            if (_monitors.SelectedItem is ComboBoxItem { Tag: string dev } && dev != S.MonitorDeviceName)
            {
                S.MonitorDeviceName = dev;
                S.OffsetX = 0;
            }
        };

        var left = Ui.Stack(
            Ui.Section("Dynamic Island"),
            Ui.Caption("Дэлгэц"), _monitors,
            Ui.SliderRow("Collapsed өргөн", S, nameof(AppSettings.IslandWidth), 120, 400, "0", 2),
            Ui.SliderRow("Өндөр", S, nameof(AppSettings.IslandHeight), 26, 60, "0", 1),
            Ui.SliderRow("Hover өргөн", S, nameof(AppSettings.HoverWidth), 200, 600, "0", 2),
            Ui.SliderRow("Panel өргөн", S, nameof(AppSettings.PanelWidth), 480, 1000, "0", 10),
            Ui.SliderRow("Panel өндөр", S, nameof(AppSettings.PanelHeight), 320, 800, "0", 10),
            Ui.SliderRow("Corner radius", S, nameof(AppSettings.CornerRadius), 0, 30, "0", 1),
            Ui.SliderRow("Тунгалаг бус байдал", S, nameof(AppSettings.BackgroundOpacity), 0.4, 1, "0.00"),
            Ui.SliderRow("Дээрээс зай (0 = notch)", S, nameof(AppSettings.TopOffset), 0, 200, "0", 1),
            Ui.Row(Ui.Caption("Background "), _background),
            Ui.SliderRow("Auto-collapse (ms)", S, nameof(AppSettings.AutoCollapseMs), 0, 3000, "0", 50),
            Ui.SliderRow("Hover мэдрэмж — delay (ms)", S, nameof(AppSettings.HoverDelayMs), 0, 800, "0", 10),
            Ui.Row(Ui.Button("Байрлал reset", _window.ResetPosition)));

        // ── Behavior ──
        _hotkey.Text = S.Hotkey;
        var right = Ui.Stack(
            Ui.Section("Behavior"),
            Ui.Toggle("Pinned — panel нээлттэй үлдэнэ", S, nameof(AppSettings.Pinned)),
            Ui.Toggle("Auto-hide — үргэлж дээш нуугдана", S, nameof(AppSettings.AutoHide)),
            Ui.Toggle("SmartDodge — цонх халхлахгүй", S, nameof(AppSettings.SmartDodge)),
            Ui.Toggle("Байрлал түгжих", S, nameof(AppSettings.LockPosition)),
            Ui.Toggle("Game mode — fullscreen үед нуугдана", S, nameof(AppSettings.GameModeAutoHide)),
            Ui.Toggle("Performance mode — effect багатай", S, nameof(AppSettings.PerformanceMode)),
            Ui.Toggle("Windows-той хамт асах", S, nameof(AppSettings.StartWithWindows)),
            Ui.Section("Шинэчлэлт"),
            _updateStatus,
            Ui.Row(_updateButton),
            Ui.Toggle("Өөрөө шинэчлэгдэнэ (өдөр бүр)", S, nameof(AppSettings.AutoUpdate)),
            Ui.Section("Global shortcut"),
            Ui.Row(_hotkey, new FrameworkElement { Width = 8 }, Ui.Button("Хэрэглэх", ApplyHotkey)),
            _hotkeyStatus,
            Ui.Section("Өгөгдөл ба privacy"),
            Ui.Caption("Бүх тохиргоо, reminder таны компьютер дээр л хадгалагдана. Keyboard уншихгүй. Voice-ийг өөрөө асаасан үед л дуу, компьютер удирдаж байх үеийн дэлгэцийн зураг Google Gemini рүү явна. Mouse-ийн байрлалыг зөвхөн нүдний animation-д ашиглана."),
            Ui.Row(
                Ui.Button("Data folder", () => OpenFolder(AppPaths.DataDir)),
                Ui.Button("Logs", () => OpenFolder(AppPaths.LogDir))));

        root.Children.Add(new ScrollViewer { Content = left, Padding = new Thickness(0, 0, 8, 0) });
        var rs = new ScrollViewer { Content = right, Padding = new Thickness(0, 0, 8, 0) };
        Grid.SetColumn(rs, 2);
        root.Children.Add(rs);
        Content = root;
    }

    public void OnShown()
    {
        var items = Monitors.All().Select(m => new ComboBoxItem { Content = m.DisplayLabel, Tag = m.Id }).ToList();
        _monitors.ItemsSource = items;
        var current = Monitors.Resolve(S.MonitorDeviceName)?.Id;
        _monitors.SelectedItem = items.FirstOrDefault(i => (string)i.Tag == current);
        _hotkeyStatus.Text = "";
        _svc.Updates.Changed += ShowUpdateState;
        ShowUpdateState();
    }

    public void OnHidden() => _svc.Updates.Changed -= ShowUpdateState;

    private void ShowUpdateState()
    {
        var u = _svc.Updates;
        _updateStatus.Text = $"MONBOT {u.CurrentVersion}. " + u.State switch
        {
            UpdateState.NotInstalled => "Zip-ээс ажиллаж байгаа хувилбар өөрөө шинэчлэгдэхгүй. Setup файлаар нэг удаа суулга.",
            UpdateState.Checking => "Шалгаж байна…",
            UpdateState.Downloading => $"Шинэ хувилбар татаж байна… {u.Progress}%",
            UpdateState.UpToDate => "Хамгийн сүүлийн хувилбар.",
            UpdateState.Ready => $"{u.NewVersion} татагдсан. Апп хаагдахад өөрөө суух бөгөөд тохиргоо хэвээр үлдэнэ.",
            UpdateState.Failed => "Шалгаж чадсангүй. Интернэтээ шалгаад дахин оролдоорой.",
            _ => "",
        };
        _updateButton.Content = u.State == UpdateState.Ready ? "Одоо шинэчлэх" : "Шинэчлэлт шалгах";
        _updateButton.IsEnabled = u.State is not (UpdateState.Checking or UpdateState.Downloading);
        _updateButton.Visibility = u.State == UpdateState.NotInstalled ? Visibility.Collapsed : Visibility.Visible;
    }

    private void UpdateClicked()
    {
        if (_svc.Updates.State == UpdateState.Ready) _svc.Updates.RequestRestart();
        else _ = _svc.Updates.CheckAsync();
    }

    private void ApplyHotkey()
    {
        var old = S.Hotkey;
        if (HotkeySpec.TryParse(_hotkey.Text, out var spec) is var error && spec is null)
        {
            Status(GlobalHotkey.Describe(error), error: true);
            return;
        }
        S.Hotkey = spec.ToString();
        var err = _window.ApplyHotkey();
        if (err is not null)
        {
            S.Hotkey = old;
            _window.ApplyHotkey();
            Status(err, error: true);
        }
        else Status($"✓ {S.Hotkey} идэвхжлээ", error: false);
    }

    private void Status(string text, bool error)
    {
        _hotkeyStatus.Text = text;
        _hotkeyStatus.Foreground = error ? Ui.Res<Brush>("DangerBrush") : Ui.Res<Brush>("AccentBrush");
    }

    private static void OpenFolder(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
        }
        catch (Exception ex) { CrashLog.Write("Folder нээх алдаа", ex); }
    }
}
