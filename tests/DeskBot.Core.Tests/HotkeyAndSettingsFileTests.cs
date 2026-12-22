using System.Text.Json;
using DeskBot.Core.Expressions;
using DeskBot.Core.Input;
using DeskBot.Core.Settings;
using DeskBot.Core.Storage;

namespace DeskBot.Core.Tests;

// Port of HotkeyTests and SettingsMigrationTests (ControlCenterLogicTests.swift), DockScreenSettingTests
// (IslandModeTests.swift) and the settings part of ActivityLogicTests.swift.

public class HotkeyTests
{
    private static HotkeySpec Parse(string text)
    {
        Assert.Equal(HotkeyError.None, HotkeySpec.TryParse(text, out var spec));
        return spec!;
    }

    [Fact]
    public void Parses_common_forms()
    {
        var a = Parse("Ctrl+Alt+Space");
        Assert.Equal(0x20u, a.VirtualKey);
        Assert.Equal(HotkeyModifiers.Control | HotkeyModifiers.Alt, a.Modifiers);
        Assert.Equal(a, Parse(AppSettings.DefaultHotkey));
        Assert.Equal(a, Parse("ctrl + option + space")); // the macOS default

        var k = Parse("Win+Shift+K");
        Assert.Equal('K', k.VirtualKey);
        Assert.Equal("Shift+Win+K", k.ToString());

        Assert.Equal(0x74u, Parse("F5").VirtualKey);
        Assert.Equal(0x7Bu, Parse("Ctrl+F12").VirtualKey);
        Assert.Equal('7', Parse("Ctrl+Alt+7").VirtualKey);
    }

    [Theory]
    [InlineData("  ", HotkeyError.Empty)]
    [InlineData(null, HotkeyError.Empty)]
    [InlineData("Space", HotkeyError.NeedsModifier)]
    [InlineData("Hyper+K", HotkeyError.UnknownModifier)]
    [InlineData("Ctrl+Ö", HotkeyError.UnknownKey)]
    [InlineData("Ctrl+F13", HotkeyError.UnknownKey)]
    [InlineData("Ctrl+F0", HotkeyError.UnknownKey)]
    [InlineData("Ctrl", HotkeyError.UnknownKey)]
    [InlineData("Alt+Space", HotkeyError.TypesCharacter)]
    [InlineData("Alt+E", HotkeyError.TypesCharacter)]
    [InlineData("Shift+Alt+K", HotkeyError.TypesCharacter)]
    [InlineData("Alt+F3", HotkeyError.None)]
    [InlineData("Alt+Tab", HotkeyError.None)]
    public void Rejects_bad_input(string? text, HotkeyError expected)
    {
        Assert.Equal(expected, HotkeySpec.TryParse(text, out var spec));
        Assert.Equal(expected == HotkeyError.None, spec is not null);
    }

    [Fact]
    public void Ctrl_alt_is_refused_when_the_layout_uses_it_as_altgr()
    {
        static bool Layout(uint vk, bool shift) => vk == 'E' && !shift; // AltGr+E = €
        Assert.Equal(HotkeyError.TypesCharacter, HotkeySpec.TryParse("Ctrl+Alt+E", out _, Layout));
        Assert.Equal(HotkeyError.None, HotkeySpec.TryParse("Ctrl+Alt+Shift+E", out _, Layout));
        Assert.Equal(HotkeyError.None, HotkeySpec.TryParse("Ctrl+Alt+Space", out _, Layout));
        Assert.Equal(HotkeyError.None, HotkeySpec.TryParse("Ctrl+E", out _, Layout));
    }

    [Theory]
    [InlineData("Ctrl+Alt+Space")]
    [InlineData("Ctrl+Shift+F12")]
    [InlineData("Win+Alt+7")]
    [InlineData("Ctrl+Esc")]
    public void Description_round_trips(string text)
    {
        var spec = Parse(text);
        Assert.Equal(spec, Parse(spec.ToString()));
    }
}

public class SettingsFileTests
{
    private static AppSettings Read(string json) => JsonSerializer.Deserialize<AppSettings>(json, JsonFileStore.Options)!;

    [Fact]
    public void V0_1_file_keeps_its_values_and_gets_new_defaults()
    {
        var s = Read("""
            { "SchemaVersion": 1, "Theme": "Matrix", "EyeSize": 1.3, "Hotkey": "ctrl+alt+space", "StartWithWindows": true,
              "MonitorDeviceName": "\\\\.\\DISPLAY2", "AutoCollapseMs": 900 }
            """).Sanitize();
        Assert.Equal(AppSettings.CurrentSchema, s.SchemaVersion);
        Assert.Equal(FaceTheme.Matrix, s.Theme);
        Assert.Equal(1.3, s.EyeSize);
        Assert.Equal(AppSettings.DefaultHotkey, s.Hotkey);
        Assert.True(s.StartWithWindows);
        Assert.Equal(@"\\.\DISPLAY2", s.MonitorDeviceName);
        Assert.Equal(900, s.AutoCollapseMs);
        Assert.Equal("Home", s.LastTab);
        Assert.True(s.ReactToCopy && s.ReactToAppLaunch && !s.ReactToDownloads);
    }

    [Fact]
    public void Every_macos_key_is_understood()
    {
        // All keys of AppSettings.CodingKeys (macos/Sources/DeskBotCore/AppSettings.swift:112-120), none at its default.
        var s = Read("""
            { "schemaVersion": 2, "theme": "Aurora", "baseMood": "Happy", "eyeShape": "Pill", "eyeSize": 1.1, "eyeSpacing": 1.2,
              "glowIntensity": 0.5, "animationSpeed": 1.5, "blinkFrequency": 2, "customColor": "#112233",
              "islandWidth": 200, "islandHeight": 40, "hoverWidth": 380, "panelWidth": 700, "panelHeight": 500, "cornerRadius": 20,
              "backgroundOpacity": 0.8, "background": "Translucent", "topOffset": 5, "offsetX": 6, "dockScreen": "Screen#1",
              "autoCollapseMs": 800, "hoverDelayMs": 200, "pinned": true, "autoHide": true, "lockPosition": true,
              "followCursor": false, "reactToGlobalClicks": false, "reducedMotion": true, "performanceMode": true,
              "gameModeAutoHide": false, "startAtLogin": true, "sleepWhenIdle": false, "hotkey": "Cmd+Option+K", "lastTab": "Face",
              "reactToCopy": false, "reactToAppLaunch": false, "reactToDownloads": true }
            """).Sanitize();
        Assert.Equal("Alt+Win+K", s.Hotkey);
        Assert.Equal("Screen#1", s.MonitorDeviceName);
        Assert.True(s.StartWithWindows);

        var defaults = new AppSettings();
        var unchanged = typeof(AppSettings).GetProperties()
            .Where(p => p.CanWrite && Equals(p.GetValue(s), p.GetValue(defaults))).Select(p => p.Name);
        // Windows-only keys, and the voice keys that macOS has not pushed yet.
        Assert.Equal([nameof(AppSettings.AutoUpdate), nameof(AppSettings.ComputerControl), nameof(AppSettings.ComputerModel),
            nameof(AppSettings.LastUpdateCheck), nameof(AppSettings.SchemaVersion), nameof(AppSettings.SmartDodge),
            nameof(AppSettings.VoiceHotkey), nameof(AppSettings.VoiceModel), nameof(AppSettings.VoiceName)], unchanged.Order());
    }

    [Fact]
    public void One_bad_value_does_not_reset_the_rest()
    {
        var s = Read("""
            { "Theme": "Rainbow", "EyeShape": 99, "EyeSize": "big", "Pinned": null, "Unknown": { "a": 1 }, "OffsetX": 12, "LastTab": "Music" }
            """);
        Assert.Equal(FaceTheme.Classic, s.Theme);
        Assert.Equal(EyeShape.Rounded, s.EyeShape);
        Assert.Equal(1, s.EyeSize);
        Assert.False(s.Pinned);
        Assert.Equal(12, s.OffsetX);
        Assert.Equal("Music", s.LastTab);
    }

    [Fact]
    public void Round_trip_keeps_every_setting()
    {
        var original = Read("""{ "Theme": "Glitch", "OffsetX": -40, "ReactToDownloads": true, "SmartDodge": false, "LastTab": "Face" }""");
        var json = JsonSerializer.Serialize(original, JsonFileStore.Options);
        var back = Read(json);
        Assert.All(typeof(AppSettings).GetProperties().Where(p => p.CanWrite),
            p => Assert.Equal(p.GetValue(original), p.GetValue(back)));
    }

    [Theory]
    [InlineData("banana")]
    [InlineData("Alt+Space")]
    [InlineData("Shift+A")]
    public void Invalid_hotkey_falls_back(string hotkey) =>
        Assert.Equal(AppSettings.DefaultHotkey, new AppSettings { Hotkey = hotkey }.Sanitize().Hotkey);

    [Fact]
    public void Nan_becomes_the_lower_bound() =>
        Assert.Equal(0.5, new AppSettings { EyeSize = double.NaN }.Sanitize().EyeSize);

    [Fact]
    public void Everything_that_watches_or_autostarts_is_off_by_default()
    {
        var s = new AppSettings();
        Assert.False(s.ReactToDownloads);
        Assert.False(s.StartWithWindows);
    }
}

public sealed class JsonFileStoreTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("deskbot-test-").FullName;
    private string File_ => Path.Combine(_dir, "settings.json");

    public void Dispose() => Directory.Delete(_dir, true);

    [Fact]
    public void Saving_over_an_existing_file_leaves_no_temporary_files()
    {
        JsonFileStore.SaveAtomic(File_, new AppSettings { EyeSize = 1.1 });
        JsonFileStore.SaveAtomic(File_, new AppSettings { EyeSize = 1.2 });
        Assert.Equal(1.2, JsonFileStore.LoadOrDefault(File_, () => new AppSettings()).EyeSize);
        Assert.Equal([File_], Directory.GetFiles(_dir));
    }

    [Fact]
    public void Locked_file_gives_the_fallback_instead_of_throwing()
    {
        File.WriteAllText(File_, "{}");
        using var locked = new FileStream(File_, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        Assert.Equal(1.4, JsonFileStore.LoadOrDefault(File_, () => new AppSettings { EyeSize = 1.4 }).EyeSize);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("42")]
    [InlineData("")]
    public void Wrong_document_is_backed_up(string content)
    {
        File.WriteAllText(File_, content);
        JsonFileStore.LoadOrDefault(File_, () => new AppSettings());
        Assert.Single(Directory.GetFiles(_dir, "settings.json.corrupt-*"));
    }
}
