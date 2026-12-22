using System.Text.Json.Serialization;
using CommunityToolkit.Mvvm.ComponentModel;
using DeskBot.Core.Expressions;
using DeskBot.Core.Input;
using DeskBot.Core.Voice;

namespace DeskBot.Core.Settings;

public enum IslandBackground
{
    Oled,
    Translucent,
}

/// <summary>
/// Бүх хэрэглэгчийн тохиргоо. PropertyChanged-ээр UI real-time preview хийж,
/// debounce-тэй хадгалагдана. JSON-оор %AppData%\DeskBot\settings.json-д.
/// </summary>
[JsonConverter(typeof(AppSettingsJsonConverter))]
public sealed partial class AppSettings : ObservableObject
{
    public const string DefaultHotkey = "Ctrl+Alt+Space";
    public const string DefaultColor = "#33E1FF";
    public const int CurrentSchema = 2;

    public int SchemaVersion { get; set; } = CurrentSchema;

    // ── Robot ──────────────────────────────
    [ObservableProperty] private FaceTheme _theme = FaceTheme.Classic;
    [ObservableProperty] private Expression _baseMood = Expression.Idle;
    [ObservableProperty] private EyeShape _eyeShape = EyeShape.Rounded;
    [ObservableProperty] private double _eyeSize = 1.0;
    [ObservableProperty] private double _eyeSpacing = 1.0;
    [ObservableProperty] private double _glowIntensity = 0.7;
    [ObservableProperty] private double _animationSpeed = 1.0;
    [ObservableProperty] private double _blinkFrequency = 1.0;
    [ObservableProperty] private string _customColor = DefaultColor;

    // ── Dynamic Island ─────────────────────
    [ObservableProperty] private double _islandWidth = 190;
    [ObservableProperty] private double _islandHeight = 34;
    [ObservableProperty] private double _hoverWidth = 360;
    [ObservableProperty] private double _panelWidth = 640;
    [ObservableProperty] private double _panelHeight = 420;
    [ObservableProperty] private double _cornerRadius = 18;
    [ObservableProperty] private double _backgroundOpacity = 0.96;
    [ObservableProperty] private IslandBackground _background = IslandBackground.Oled;
    [ObservableProperty] private double _topOffset = 0;
    [ObservableProperty] private double _offsetX = 0;
    [ObservableProperty] private string _monitorDeviceName = "";
    [ObservableProperty] private int _autoCollapseMs = 700;
    [ObservableProperty] private int _hoverDelayMs = 120;

    // ── Behavior ───────────────────────────
    [ObservableProperty] private bool _pinned;
    [ObservableProperty] private bool _autoHide;
    [ObservableProperty] private bool _lockPosition;
    [ObservableProperty] private bool _followCursor = true;
    [ObservableProperty] private bool _reactToGlobalClicks = true;
    [ObservableProperty] private bool _reducedMotion;
    [ObservableProperty] private bool _performanceMode;
    [ObservableProperty] private bool _gameModeAutoHide = true;
    [ObservableProperty] private bool _startWithWindows;
    [ObservableProperty] private bool _sleepWhenIdle = true;
    [ObservableProperty] private string _hotkey = DefaultHotkey;
    /// <summary>The Control Center tab that was open last.</summary>
    [ObservableProperty] private string _lastTab = "Home";
    /// <summary>Windows-only. Tuck the Island away while a window covers its place. AutoHide wins when both are on.</summary>
    [ObservableProperty] private bool _smartDodge = true;

    // ── Reactions ──────────────────────────
    /// <summary>✓ after a copy. The clipboard content is never read.</summary>
    [ObservableProperty] private bool _reactToCopy = true;
    [ObservableProperty] private bool _reactToAppLaunch = true;
    [ObservableProperty] private bool _reactToDownloads;

    // ── Updates ────────────────────────────
    /// <summary>Look for a new version once a day and download it. Installed copies only.</summary>
    [ObservableProperty] private bool _autoUpdate = true;
    [ObservableProperty] private DateTimeOffset? _lastUpdateCheck;

    // ── Voice (Gemini Live) ────────────────
    // The API key is not a setting: it lives in Windows Credential Manager.
    /// <summary>Lets the voice session use the mouse and keyboard. Sends screenshots to Google while a task runs.</summary>
    [ObservableProperty] private bool _computerControl;
    [ObservableProperty] private string _voiceHotkey = VoiceConfig.DefaultHotkey;
    [ObservableProperty] private string _voiceModel = VoiceConfig.DefaultLiveModel;
    [ObservableProperty] private string _voiceName = VoiceConfig.DefaultVoice;
    [ObservableProperty] private string _computerModel = VoiceConfig.DefaultComputerModel;

    /// <summary>Гараар засагдсан эсвэл эвдэрсэн утгуудыг аюулгүй хүрээнд оруулна.</summary>
    public AppSettings Sanitize()
    {
        EyeSize = Clamp(EyeSize, 0.5, 1.6);
        EyeSpacing = Clamp(EyeSpacing, 0.6, 1.8);
        GlowIntensity = Clamp(GlowIntensity, 0, 1);
        AnimationSpeed = Clamp(AnimationSpeed, 0.25, 2.5);
        BlinkFrequency = Clamp(BlinkFrequency, 0.2, 3);
        IslandWidth = Clamp(IslandWidth, 120, 400);
        IslandHeight = Clamp(IslandHeight, 26, 60);
        HoverWidth = Clamp(HoverWidth, IslandWidth, 600);
        PanelWidth = Clamp(PanelWidth, 480, 1000);
        PanelHeight = Clamp(PanelHeight, 320, 800);
        CornerRadius = Clamp(CornerRadius, 0, 30);
        BackgroundOpacity = Clamp(BackgroundOpacity, 0.4, 1);
        TopOffset = Clamp(TopOffset, 0, 400);
        OffsetX = Clamp(OffsetX, -4000, 4000);
        AutoCollapseMs = Math.Clamp(AutoCollapseMs, 0, 10_000);
        HoverDelayMs = Math.Clamp(HoverDelayMs, 0, 2000);
        BaseMood = ExpressionRules.SanitizeBaseMood(BaseMood);
        Hotkey = HotkeySpec.TryParse(Hotkey, out var spec) == HotkeyError.None ? spec!.ToString() : DefaultHotkey;
        VoiceHotkey = HotkeySpec.TryParse(VoiceHotkey, out var voice) == HotkeyError.None ? voice!.ToString() : VoiceConfig.DefaultHotkey;
        VoiceModel = Name(VoiceModel, VoiceConfig.DefaultLiveModel);
        VoiceName = Name(VoiceName, VoiceConfig.DefaultVoice);
        ComputerModel = Name(ComputerModel, VoiceConfig.DefaultComputerModel);
        if (!IsHexColor(CustomColor)) CustomColor = DefaultColor;
        MonitorDeviceName ??= "";
        if (string.IsNullOrWhiteSpace(LastTab)) LastTab = "Home";
        return this;
    }

    private static double Clamp(double v, double lo, double hi) => double.IsNaN(v) ? lo : Math.Clamp(v, lo, hi);

    /// <summary>Model and voice names become part of a web address, so only plain characters are accepted.</summary>
    private static string Name(string? s, string fallback) =>
        !string.IsNullOrEmpty(s) && s.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '_') ? s : fallback;

    public static bool IsHexColor(string? s) =>
        s is { Length: 7 } && s[0] == '#' && s.AsSpan(1).IndexOfAnyExcept("0123456789abcdefABCDEF") < 0;
}
