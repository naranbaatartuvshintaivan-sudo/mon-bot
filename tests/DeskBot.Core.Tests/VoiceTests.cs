using System.Text;
using System.Text.Json.Nodes;
using DeskBot.Core.Companion;
using DeskBot.Core.Diagnostics;
using DeskBot.Core.Expressions;
using DeskBot.Core.Island;
using DeskBot.Core.Settings;
using DeskBot.Core.Voice;

namespace DeskBot.Core.Tests;

public class LiveProtocolTests
{
    private static LiveMessage Parse(string json) => LiveProtocol.Parse(Encoding.UTF8.GetBytes(json))!;

    [Fact]
    public void Setup_asks_for_audio_transcripts_and_tools()
    {
        var setup = JsonNode.Parse(LiveProtocol.Setup("gemini-3.8-live", "Puck", "hi", LiveTools.Declarations(true)))!["setup"]!;
        Assert.Equal("models/gemini-3.8-live", (string?)setup["model"]);
        Assert.Equal("AUDIO", (string?)setup["generationConfig"]!["responseModalities"]![0]);
        Assert.NotNull(setup["inputAudioTranscription"]);
        Assert.NotNull(setup["outputAudioTranscription"]);
        Assert.Null(setup["generationConfig"]!["thinkingConfig"]); // 3.8 Live refuses it
        Assert.DoesNotContain("key=", LiveProtocol.Endpoint);
    }

    [Fact]
    public void Audio_message_declares_the_rate()
    {
        var audio = JsonNode.Parse(LiveProtocol.Audio([1, 2, 3, 4]))!["realtimeInput"]!["audio"]!;
        Assert.Equal("audio/pcm;rate=16000", (string?)audio["mimeType"]);
        Assert.Equal([1, 2, 3, 4], Convert.FromBase64String((string)audio["data"]!));
    }

    [Fact]
    public void Reads_audio_text_and_turn_flags()
    {
        var m = Parse("""
            {"serverContent":{"modelTurn":{"parts":[{"inlineData":{"mimeType":"audio/pcm;rate=24000","data":"AQI="}},{"text":"x"}]},
             "outputTranscription":{"text":"Сайн уу"},"inputTranscription":{"text":"hi"},"interrupted":true,"turnComplete":true},"newField":1}
            """);
        Assert.Equal([1, 2], Assert.Single(m.Audio));
        Assert.Equal(("Сайн уу", "hi", true, true), (m.RobotText, m.UserText, m.Interrupted, m.TurnComplete));
    }

    [Fact]
    public void Reads_tool_calls_and_cancellations()
    {
        var call = Assert.Single(Parse("""{"toolCall":{"functionCalls":[{"id":"c1","name":"control_computer","args":{"task":"open Notepad"}}]}}""").ToolCalls);
        Assert.Equal(new VoiceAction.ControlComputer("open Notepad"), LiveTools.Parse(call));
        Assert.Equal(["c1"], Parse("""{"toolCallCancellation":{"ids":["c1"]}}""").CancelledCalls);
        Assert.True(Parse("""{"setupComplete":{}}""").SetupComplete);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[1]")]
    public void Ignores_what_is_not_an_object(string text) => Assert.Null(LiveProtocol.Parse(Encoding.UTF8.GetBytes(text)));
}

public class LiveToolsTests
{
    private static VoiceAction Parse(string name, string args) => LiveTools.Parse(new("1", name, (JsonObject)JsonNode.Parse(args)!));

    [Fact]
    public void Computer_tools_exist_only_when_allowed()
    {
        static string?[] Names(bool on) => [.. LiveTools.Declarations(on).Select(t => (string?)t!["name"])];
        Assert.DoesNotContain("control_computer", Names(false));
        Assert.Contains("control_computer", Names(true));
        Assert.Contains("stop_computer", Names(true));
    }

    [Theory]
    [InlineData("control_computer", "{}")]
    [InlineData("control_computer", """{"task":5}""")]
    [InlineData("set_expression", """{"expression":"Angry"}""")]
    [InlineData("add_reminder", """{"title":"x","minutes_from_now":0}""")]
    [InlineData("add_reminder", """{"title":"x","minutes_from_now":99999999}""")]
    [InlineData("music_control", """{"action":"delete"}""")]
    [InlineData("run_shell", """{"command":"calc"}""")]
    public void Refuses_bad_arguments(string name, string args) => Assert.IsType<VoiceAction.Unknown>(Parse(name, args));

    [Fact]
    public void Accepts_good_arguments()
    {
        Assert.Equal(new VoiceAction.SetExpression(Expression.Happy), Parse("set_expression", """{"expression":"happy"}"""));
        Assert.Equal(new VoiceAction.AddReminder("Ус уух", 30), Parse("add_reminder", """{"title":" Ус уух ","minutes_from_now":30}"""));
        Assert.Equal(new VoiceAction.Music("next"), Parse("music_control", """{"action":"next"}"""));
    }
}

public class VoiceSessionLogicTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 22, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Ends_after_silence_but_not_during_a_task()
    {
        var t = new VoiceTimeout();
        t.Start(T0);
        Assert.False(t.Tick(T0.AddSeconds(7), false));
        Assert.False(t.Tick(T0.AddSeconds(200), true));
        Assert.False(t.Tick(T0.AddSeconds(207), false));
        Assert.True(t.Tick(T0.AddSeconds(208), false));
    }

    [Fact]
    public void Ends_after_the_maximum_talk_time_even_with_noise()
    {
        var t = new VoiceTimeout();
        t.Start(T0);
        for (var s = 1; s < 180; s++) { t.Activity(T0.AddSeconds(s)); Assert.False(t.Tick(T0.AddSeconds(s), false)); }
        t.Activity(T0.AddSeconds(180));
        Assert.True(t.Tick(T0.AddSeconds(180), false));
    }

    [Fact]
    public void Meter_rises_with_sound_and_falls_with_silence()
    {
        var meter = new VoiceLevelMeter();
        var loud = new byte[4800];
        for (var i = 0; i < loud.Length; i += 2) (loud[i], loud[i + 1]) = (0, (byte)(i % 4 == 0 ? 0x40 : 0xC0));
        Assert.True(meter.Add(loud, 24_000) > 0.8);
        for (var i = 0; i < 10; i++) meter.Add(new byte[4800], 24_000);
        Assert.True(meter.Level < 0.05);
    }

    [Fact]
    public void Voice_face_wins_over_music_and_loses_to_a_reminder()
    {
        var machine = new ExpressionStateMachine();
        var r = new CompanionReactions(machine);
        r.Music(true, T0);
        r.Voice(Expression.Speaking, T0.AddSeconds(1));
        Assert.Equal(Expression.Speaking, machine.Current);
        r.ReminderFired(T0.AddSeconds(2));
        Assert.Equal(Expression.Reminder, machine.Current);
        r.SyncReminders(false, T0.AddSeconds(3));
        r.Voice(null, T0.AddSeconds(4));
        Assert.Equal(Expression.Music, machine.Current);
    }

    [Fact]
    public void Eyes_follow_the_voice_only_while_speaking()
    {
        var a = new FaceAnimator();
        a.SetVoiceLevel(1);
        Assert.Equal(FaceLibrary.For(Expression.Idle), a.To);
        a.SetExpression(Expression.Speaking);
        a.SetVoiceLevel(1);
        Assert.Equal(0.72, a.To.EyeHeight, 3);
    }

    [Fact]
    public void Voice_mode_ignores_the_pointer_and_returns_to_collapsed()
    {
        var m = new IslandModeMachine();
        m.StartVoice();
        m.Pointer(true, T0, TimeSpan.Zero, TimeSpan.Zero);
        m.Pointer(false, T0.AddSeconds(1), TimeSpan.Zero, TimeSpan.Zero);
        Assert.Null(m.Tick(T0.AddSeconds(9), false));
        Assert.Equal(IslandMode.Voice, m.Mode);
        m.FinishVoice();
        Assert.Equal(IslandMode.Collapsed, m.Mode);
    }
}

public class VoiceSettingsTests
{
    [Fact]
    public void Computer_control_is_off_by_default_and_no_setting_can_hold_the_key()
    {
        Assert.False(new AppSettings().ComputerControl);
        Assert.DoesNotContain(typeof(AppSettings).GetProperties(), p => p.Name.Contains("ApiKey", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Model_names_cannot_change_the_address()
    {
        var s = new AppSettings { VoiceModel = "x?key=1", ComputerModel = "../files", VoiceName = "", VoiceHotkey = "V" }.Sanitize();
        Assert.Equal((VoiceConfig.DefaultLiveModel, VoiceConfig.DefaultComputerModel, VoiceConfig.DefaultVoice, VoiceConfig.DefaultHotkey),
            (s.VoiceModel, s.ComputerModel, s.VoiceName, s.VoiceHotkey));
    }

    [Fact]
    public void Log_never_shows_a_key() =>
        Assert.Equal("bad <key> end", LogRules.Redact("bad " + "AIza" + new string('x', 35) + " end"));
}
