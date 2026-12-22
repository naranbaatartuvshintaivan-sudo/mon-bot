using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DeskBot.App.Features.ControlCenter;
using DeskBot.App.Infrastructure;
using DeskBot.App.Infrastructure.Windows;
using DeskBot.App.Services;
using DeskBot.App.Services.Voice;
using DeskBot.App.UI;
using DeskBot.Core.Settings;

namespace DeskBot.App.Features.Voice;

/// <summary>Three steps from nothing to talking: get a key, paste it, press Talk.</summary>
public sealed class VoicePanel : UserControl, IFeaturePanel
{
    private static readonly Uri KeyPage = new("https://aistudio.google.com/apikey");

    private readonly AppServices _svc;
    private readonly PasswordBox _key = new() { MinWidth = 270, MaxLength = 400 };
    private readonly TextBlock _status = Ui.Caption("");
    private readonly TextBlock _hint;
    private readonly Button _save, _remove, _talk;

    public VoicePanel(AppServices svc)
    {
        _svc = svc;
        _save = Ui.Button("Хадгалах", Save, accent: true);
        _remove = Ui.Button("Key устгах", Remove);
        _talk = Ui.Button("Ярьж эхлэх", _svc.Voice.Start, accent: true);
        _key.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) Save(); };
        _key.PasswordChanged += (_, _) => _save.IsEnabled = _key.Password.Trim().Length > 0;
        _save.IsEnabled = false;
        _hint = Ui.Text($"эсвэл хаанаас ч  {_svc.Settings.VoiceHotkey}");
        _hint.Margin = new Thickness(6, 0, 0, 0);
        _hint.VerticalAlignment = _talk.VerticalAlignment = _save.VerticalAlignment = VerticalAlignment.Center;
        _status.Margin = new Thickness(0, 4, 0, 0);

        Content = new ScrollViewer
        {
            Padding = new Thickness(0, 0, 8, 0),
            Content = Ui.Stack(
                Ui.Card(Ui.Stack(
                    Ui.Text("1.  API KEY-ГЭЭ ЭНД ТАВЬ", 15, FontWeights.Bold),
                    Gap(Ui.Caption("«Key авах» дараад Gemini key-гээ хуулж, энд Ctrl+V дар. Key зөвхөн энэ компьютерт хадгалагдана.")),
                    Ui.Row(_key, new FrameworkElement { Width = 8 }, _save, Ui.Button("Key авах", () => ComputerAgent.OpenInBrowser(KeyPage)), _remove),
                    _status)),
                Ui.Card(Ui.Stack(
                    Ui.Text("2.  Компьютер удирдах", 15, FontWeights.Bold),
                    Gap(Ui.Toggle("MON BOT миний хулгана, гарыг ашиглаж болно", _svc.Settings, nameof(AppSettings.ComputerControl))),
                    Ui.Caption("Дэлгэцийн зураг Google руу явна: нууц үг, банкны цонхоо хаа. Хулгана хөдөлгөвөл зогсоно."))),
                Ui.Card(Ui.Stack(
                    Ui.Text("3.  Ярь", 15, FontWeights.Bold),
                    Gap(Ui.Row(_talk, _hint)),
                    Ui.Caption("Дахин дарвал зогсоно. 8 секунд чимээгүй бол өөрөө унтарна. Бусад үед микрофон хаалттай.")))),
        };
    }

    private static FrameworkElement Gap(FrameworkElement e) { e.Margin = new Thickness(0, 4, 0, 4); return e; }

    public void OnShown()
    {
        if (_svc.Voice.LastProblem is { } problem) Status(problem, error: true);
        else Status(ApiKeyStore.HasKey ? "✓ Key хадгалагдсан" : "Key алга. Эхлээд key-гээ тавь.", error: false);
        Refresh();
    }

    public void OnHidden() => _key.Clear();

    private void Refresh()
    {
        var saved = ApiKeyStore.HasKey;
        _remove.Visibility = saved ? Visibility.Visible : Visibility.Collapsed;
        _talk.IsEnabled = saved;
    }

    private async void Save()
    {
        // A copied key often brings a line break or a space along.
        var key = string.Concat(_key.Password.Where(c => !char.IsWhiteSpace(c)));
        if (key.Length == 0) return;
        if (key.Any(c => c is < '!' or > '~')) { Status("Энэ key биш байна. AI Studio дээр Copy дараад дахин тавь.", error: true); return; }

        _save.IsEnabled = false;
        Status("Шалгаж байна…", error: false);
        try
        {
            await GeminiApi.CheckAsync(key, _svc.Settings.VoiceModel);
            ApiKeyStore.Save(key);
            _key.Clear();
            Status("✓ Key ажиллаж байна. Одоо 3-р алхам руу ор.", error: false);
        }
        catch (GeminiException ex) { Status(ex.Message, error: true); }
        catch (Exception ex)
        {
            CrashLog.Write("Saving the key failed", ex);
            Status("Key хадгалагдсангүй. Дахин оролд.", error: true);
        }
        _save.IsEnabled = _key.Password.Length > 0;
        Refresh();
    }

    private void Remove()
    {
        _svc.Voice.Stop();
        ApiKeyStore.Delete();
        Status("Key устсан.", error: false);
        Refresh();
    }

    private void Status(string text, bool error)
    {
        _status.Text = text;
        _status.Foreground = Ui.Res<Brush>(error ? "DangerBrush" : text.StartsWith('✓') ? "AccentBrush" : "TextSecondary");
    }
}
