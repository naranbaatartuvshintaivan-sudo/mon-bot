using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using DeskBot.App.Infrastructure;
using DeskBot.App.Infrastructure.Windows;
using DeskBot.Core.Expressions;
using DeskBot.Core.Settings;
using DeskBot.Core.Voice;

namespace DeskBot.App.Services.Voice;

/// <summary>
/// One conversation with Gemini Live: microphone, voice, face, tools and the computer task.
/// Nothing is recorded or sent before <see cref="Start"/>. Use it from the UI thread.
/// </summary>
public sealed class VoiceService : IDisposable
{
    private readonly AppSettings _settings;
    private readonly CompanionBrain _brain;
    private readonly ReminderService _reminders;
    private readonly MediaService _media;
    private readonly DispatcherTimer _tick = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(50) };
    private readonly VoiceTimeout _timeout = new();

    private CancellationTokenSource? _session;
    private LiveClient? _client;
    private VoiceAudio? _audio;
    private CancellationTokenSource? _task;
    private string? _taskCallId;
    private TaskCompletionSource<bool>? _question;
    private Expression? _mood;
    private string _userText = "", _robotText = "", _step = "";
    private bool _robotTurnEnded = true;

    public VoiceService(AppSettings settings, CompanionBrain brain, ReminderService reminders, MediaService media)
    {
        (_settings, _brain, _reminders, _media) = (settings, brain, reminders, media);
        _tick.Tick += (_, _) => OnTick();
    }

    public VoicePhase Phase { get; private set; }
    /// <summary>The words or the step to show under the status.</summary>
    public string Line { get; private set; } = "";
    public string? LastProblem { get; private set; }
    public bool IsActive => Phase != VoicePhase.Off;
    /// <summary>Set by the Island, which exists after this service.</summary>
    public IAgentStage? Stage { get; set; }

    /// <summary>Phase or Line changed.</summary>
    public event Action? Changed;
    /// <summary>The loudness of the robot's voice, 0..1.</summary>
    public event Action<double>? VoiceLevel;
    /// <summary>The session could not start or broke off; <see cref="LastProblem"/> tells the user why.</summary>
    public event Action? Problem;
    public event Action? KeyMissing;

    public void Toggle()
    {
        if (IsActive) Stop(); else Start();
    }

    public async void Start()
    {
        if (IsActive) return;
        LastProblem = null;
        if (ApiKeyStore.Read() is not { } key) { KeyMissing?.Invoke(); return; }

        var session = _session = new CancellationTokenSource();
        try
        {
            Show(VoicePhase.Connecting, "");
            await RunAsync(key, session.Token);
        }
        catch (OperationCanceledException) when (session.IsCancellationRequested) { }
        catch (GeminiException ex) { if (!session.IsCancellationRequested) Fail(ex.Message); }
        catch (Exception ex)
        {
            CrashLog.Write("Voice session failed", ex);
            if (!session.IsCancellationRequested) Fail("Алдаа гарлаа. Дахин оролд.");
        }
    }

    public void Stop()
    {
        if (_session is not { } session) return;
        _session = null;
        session.Cancel();
        Answer(false);
        _task?.Cancel();
        _taskCallId = null;
        _tick.Stop();
        _audio?.Dispose();
        _audio = null;
        _client?.Dispose();
        _client = null;
        _mood = null;
        (_userText, _robotText, _step) = ("", "", "");
        _robotTurnEnded = true;
        VoiceLevel?.Invoke(0);
        Show(VoicePhase.Off, "");
    }

    /// <summary>The user pressed Allow or Deny.</summary>
    public void Answer(bool allow) => _question?.TrySetResult(allow);

    private void Fail(string message)
    {
        Stop();
        _brain.ReportError();
        LastProblem = message;
        Problem?.Invoke();
    }

    private async Task RunAsync(string key, CancellationToken ct)
    {
        var client = _client = new LiveClient();
        var control = _settings.ComputerControl;
        await client.ConnectAsync(key, LiveProtocol.Setup(_settings.VoiceModel, _settings.VoiceName,
            LiveTools.Instructions(control, DateTimeOffset.Now), LiveTools.Declarations(control)), ct);

        await foreach (var message in client.ReceiveAsync(ct))
        {
            ct.ThrowIfCancellationRequested();
            if (message.SetupComplete && _audio is null) StartAudio(client);
            Handle(message, key, ct);
        }
    }

    private void StartAudio(LiveClient client)
    {
        var audio = _audio = new VoiceAudio();
        audio.Captured += pcm => client.Send(LiveProtocol.Audio(pcm));
        audio.Failed += () => _tick.Dispatcher.BeginInvoke(() => { if (_audio == audio) Fail("Микрофон салсан байна."); });
        audio.Start();
        _timeout.Start(DateTimeOffset.Now);
        _tick.Start();
        OnTick();
    }

    private void Handle(LiveMessage m, string key, CancellationToken ct)
    {
        if (m.Interrupted) _audio?.Flush();
        foreach (var chunk in m.Audio) _audio?.Play(chunk);

        if (m.UserText.Length > 0)
        {
            if (_robotText.Length > 0) (_userText, _robotText) = ("", ""); // a new question replaces the old exchange
            _userText += m.UserText;
        }
        if (m.RobotText.Length > 0)
        {
            if (_robotTurnEnded) _robotText = "";
            _robotTurnEnded = false;
            _robotText += m.RobotText;
        }
        if (m.TurnComplete) _robotTurnEnded = true;
        if (m.UserText.Length > 0 || m.RobotText.Length > 0 || m.Audio.Count > 0) _timeout.Activity(DateTimeOffset.Now);

        foreach (var id in m.CancelledCalls)
            if (id == _taskCallId) { _taskCallId = null; _task?.Cancel(); }
        foreach (var call in m.ToolCalls) RunTool(call, key, ct);
    }

    private void RunTool(LiveToolCall call, string key, CancellationToken ct)
    {
        switch (LiveTools.Parse(call))
        {
            case VoiceAction.ControlComputer when !_settings.ComputerControl || Stage is null:
                Reply(call, error: "Computer control is turned off in the Voice tab.");
                break;
            case VoiceAction.ControlComputer when _task is not null:
                Reply(call, error: "Another computer task is still running. Stop it first.");
                break;
            case VoiceAction.ControlComputer a:
                _ = RunComputerAsync(call, a.Task, key, ct);
                break;
            case VoiceAction.StopComputer:
                Reply(call, _task is null ? "Nothing was running." : "Stopped.");
                _task?.Cancel();
                break;
            case VoiceAction.SetExpression a:
                _mood = a.Expression;
                Reply(call, "ok");
                break;
            case VoiceAction.AddReminder a:
                var due = DateTimeOffset.Now.AddMinutes(a.Minutes);
                _reminders.Add(a.Title, due);
                Reply(call, $"Saved for {due:yyyy-MM-dd HH:mm}.");
                break;
            case VoiceAction.Music when _media.Current is null:
                Reply(call, error: "No music app is open.");
                break;
            case VoiceAction.Music a:
                _ = a.Command switch { "next" => _media.NextAsync(), "previous" => _media.PreviousAsync(), _ => _media.PlayPauseAsync() };
                Reply(call, "ok");
                break;
            case VoiceAction.Unknown a:
                Reply(call, error: a.Error);
                break;
        }
    }

    private async Task RunComputerAsync(LiveToolCall call, string task, string key, CancellationToken ct)
    {
        using var source = _task = CancellationTokenSource.CreateLinkedTokenSource(ct);
        _taskCallId = call.Id;
        _step = task;
        string? result = null, error = null;
        try
        {
            var agent = new ComputerAgent(key, _settings.ComputerModel, _settings.MonitorDeviceName, Stage!, s => { if (s.Length > 0) _step = s; }, AskAsync);
            result = await agent.RunAsync(task, source.Token);
        }
        catch (OperationCanceledException) { error = "Stopped by the user. It may be half done."; }
        catch (GeminiException ex) { error = ex.Message; }
        catch (Exception ex)
        {
            CrashLog.Write("Computer task failed", ex);
            error = "The task failed because of an error in MON BOT.";
        }
        if (_task == source) _task = null;
        if (ct.IsCancellationRequested) return;
        _step = "";
        _timeout.Activity(DateTimeOffset.Now);
        if (_taskCallId == call.Id) Reply(call, result, error); // a cancelled call must not be answered
        _taskCallId = null;
    }

    private async Task<bool> AskAsync(string question, CancellationToken ct)
    {
        var answer = _question = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var _ = ct.Register(() => answer.TrySetCanceled(ct));
        var step = _step;
        _step = question;
        OnTick();
        try { return await answer.Task; }
        finally
        {
            _question = null;
            _step = step;
        }
    }

    private void Reply(LiveToolCall call, string? result = null, string? error = null) =>
        _client?.Send(LiveProtocol.ToolResponse(call.Id, call.Name,
            error is null ? new JsonObject { ["result"] = result } : new JsonObject { ["error"] = error }));

    private void OnTick()
    {
        if (_audio is not { } audio) return;
        var now = DateTimeOffset.Now;
        var speaking = audio.IsSpeaking;
        if (speaking || audio.MicLevel > VoiceConfig.SpeechLevel) _timeout.Activity(now);
        if (_timeout.Tick(now, _task is not null)) { Stop(); return; }

        VoiceLevel?.Invoke(speaking ? audio.VoiceLevel : 0);
        if (!speaking && _robotTurnEnded) _mood = null;
        var phase = _question is not null ? VoicePhase.Asking
            : speaking ? VoicePhase.Speaking
            : _task is not null ? VoicePhase.Working
            : VoicePhase.Listening;
        Show(phase, phase switch
        {
            VoicePhase.Asking or VoicePhase.Working => _step,
            VoicePhase.Speaking => _robotText,
            _ => _userText.Length > 0 && _robotText.Length == 0 ? _userText : _robotText,
        });
    }

    private void Show(VoicePhase phase, string line)
    {
        _brain.Voice(phase switch
        {
            VoicePhase.Off => null,
            VoicePhase.Connecting or VoicePhase.Working => Expression.Processing,
            VoicePhase.Asking => Expression.Confused,
            VoicePhase.Speaking => _mood ?? Expression.Speaking,
            _ => Expression.Listening,
        });
        if (phase == Phase && line == Line) return;
        (Phase, Line) = (phase, line);
        Changed?.Invoke();
    }

    public void Dispose() => Stop();
}
