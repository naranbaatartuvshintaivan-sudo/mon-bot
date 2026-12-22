using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using DeskBot.App.Infrastructure;
using DeskBot.App.Infrastructure.Windows;
using DeskBot.Core.Computer;
using static DeskBot.App.Infrastructure.Windows.NativeMethods;

namespace DeskBot.App.Services.Voice;

/// <summary>What the agent needs from the Island.</summary>
public interface IAgentStage
{
    /// <summary>Hides the Island from screenshots while a task runs. The user still sees it.</summary>
    void HideFromCapture(bool hide);
    /// <summary>Lets the agent's clicks pass through the Island, so it can never press its own Allow button.</summary>
    void ClickThrough(bool on);
}

/// <summary>
/// Runs one task: screenshot → Gemini computer use → mouse and keyboard → screenshot, until the model is done.
/// Stops when the user moves the mouse, presses Stop, or a limit is reached. Runs on the UI thread between awaits.
/// </summary>
internal sealed class ComputerAgent(string key, string model, string monitorId, IAgentStage stage,
    Action<string> onStep, Func<string, CancellationToken, Task<bool>> askUser)
{
    /// <summary>Windows needs a moment to show the effect of a step.</summary>
    private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(700);

    private readonly InputSender _input = new();
    private ScreenMap _map;
    private (int X, int Y)? _cursor;

    /// <returns>One sentence about the result, for the voice model.</returns>
    public async Task<string> RunAsync(string task, CancellationToken ct)
    {
        var monitor = Monitors.Resolve(monitorId) ?? throw new GeminiException("Дэлгэц олдсонгүй.");
        _map = new ScreenMap(monitor.Bounds.ToRectD());
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(ActionPolicy.MaxDuration);

        stage.HideFromCapture(true);
        try
        {
            var contents = new JsonArray(ComputerProtocol.FirstTurn(task, await ShotAsync()));
            for (var turnNumber = 0; turnNumber < ActionPolicy.MaxTurns; turnNumber++)
            {
                var turn = await GeminiApi.GenerateAsync(key, model, contents, limit.Token);
                if (turn.Calls.Count == 0)
                    return turn.Text.Length > 0 ? turn.Text : $"Stopped without a result ({turn.FinishReason}).";
                contents.Add(turn.Content!.DeepClone());

                var results = new List<JsonObject>();
                foreach (var call in turn.Calls)
                {
                    var (error, acknowledged, stop) = await StepAsync(call, limit.Token);
                    if (stop is not null) return stop;
                    results.Add(ComputerProtocol.Result(call, error, acknowledged));
                }
                await Task.Delay(Settle, limit.Token);
                contents.Add(ComputerProtocol.ResultTurn(results, await ShotAsync()));
                ComputerProtocol.DropOldScreenshots(contents);
            }
            return "Stopped: the task needed too many steps. It may be half done.";
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return "Stopped: the task took longer than five minutes. It may be half done.";
        }
        finally
        {
            try { _input.ReleaseAll(); }
            catch (InvalidOperationException ex) { CrashLog.Write("Releasing keys failed", ex); }
            stage.HideFromCapture(false);
        }
    }

    private async Task<(string? Error, bool Acknowledged, string? Stop)> StepAsync(ComputerCall call, CancellationToken ct)
    {
        if (UserTookOver()) return (null, false, "Stopped: the user moved the mouse to take over.");
        if (call.IsBlocked) return (null, false, "Stopped: Gemini blocked this step for safety.");
        if (ComputerAction.Parse(call.Name, call.Args, out var error) is not { } action) return (error, false, null);

        onStep(call.Intent);
        var question = call.NeedsConfirmation
            ? (call.Explanation.Length > 0 ? call.Explanation : call.Intent)
            : ActionPolicy.NeedsApproval(action, ForegroundRunsCommands());
        if (question is not null)
        {
            var before = GetForegroundWindow();
            if (!await askUser(question, ct)) return (null, false, "Stopped: the user did not allow this step.");
            _cursor = null; // the user moved the mouse to answer
            if (ForegroundProbe.IsOwn(GetForegroundWindow()))
            {
                SetForegroundWindow(before); // the click on the Island may have taken the focus
                await Task.Delay(150, ct);
            }
            // Permission was given for the window the user saw.
            if (GetForegroundWindow() != before) return ("The active window changed while the user was asked. Look again.", false, null);
        }

        try { await DoAsync(action, ct); }
        catch (InvalidOperationException ex)
        {
            CrashLog.Write("Computer step failed", ex);
            return ("Windows did not accept this step", call.NeedsConfirmation, null);
        }
        return (null, call.NeedsConfirmation, null);
    }

    private async Task DoAsync(ComputerAction action, CancellationToken ct)
    {
        switch (action)
        {
            case ComputerAction.Click c:
                await PointerAsync(c.At, () => _input.ClickAsync(c.Button, c.Count, ct), ct);
                break;
            case ComputerAction.Move m:
                await PointerAsync(m.At, () => Task.CompletedTask, ct);
                break;
            case ComputerAction.Press p:
                await PointerAsync(p.At, () => { _input.HoldMouse(p.Down); return Task.CompletedTask; }, ct);
                break;
            case ComputerAction.Scroll s:
                await PointerAsync(s.At, () => { _input.Scroll(s.Dx, s.Dy); return Task.CompletedTask; }, ct);
                break;
            case ComputerAction.Drag d:
                await PointerAsync(d.From, async () =>
                {
                    _input.HoldMouse(true);
                    try
                    {
                        var (a, b) = (_map.ToPixels(d.From), _map.ToPixels(d.To));
                        for (var i = 1; i <= 12; i++) // apps ignore a drag that jumps
                        {
                            await Task.Delay(20, ct);
                            MoveTo(a.X + (b.X - a.X) * i / 12, a.Y + (b.Y - a.Y) * i / 12);
                        }
                        await Task.Delay(60, ct);
                    }
                    finally { _input.HoldMouse(false); }
                }, ct);
                break;
            case ComputerAction.TypeText t:
                await _input.TypeAsync(t.Text, ct);
                if (t.Enter) _input.Press([KeyNames.Enter]);
                break;
            case ComputerAction.Keys k:
                _input.Press(k.Codes);
                break;
            case ComputerAction.Hold h:
                _input.Hold(h.Codes, h.Down);
                break;
            case ComputerAction.Navigate n:
                OpenInBrowser(n.Url);
                await Task.Delay(1500, ct);
                break;
            case ComputerAction.Wait w:
                await Task.Delay(TimeSpan.FromSeconds(w.Seconds), ct);
                break;
        }
    }

    private async Task PointerAsync(DeskBot.Core.Geometry.Vec2? at, Func<Task> act, CancellationToken ct)
    {
        stage.ClickThrough(true);
        try
        {
            if (at is { } point)
            {
                var (x, y) = _map.ToPixels(point);
                MoveTo(x, y);
                await Task.Delay(60, ct);
            }
            await act();
            await Task.Delay(80, CancellationToken.None); // Windows delivers the click after SendInput returns
        }
        finally { stage.ClickThrough(false); }
    }

    private void MoveTo(int x, int y)
    {
        _input.MoveTo(x, y);
        _cursor = (x, y);
    }

    private bool UserTookOver() =>
        _cursor is { } c && GetCursorPos(out var p)
        && Math.Max(Math.Abs(p.X - c.X), Math.Abs(p.Y - c.Y)) > ActionPolicy.TakeoverDistance;

    private Task<byte[]> ShotAsync()
    {
        var bounds = _map.Monitor;
        return Task.Run(() => ScreenShot.Take(bounds));
    }

    public static void OpenInBrowser(Uri url) => Process.Start(new ProcessStartInfo(url.AbsoluteUri) { UseShellExecute = true })?.Dispose();

    private static bool ForegroundRunsCommands()
    {
        var window = GetForegroundWindow();
        GetWindowThreadProcessId(window, out var pid);
        var name = new StringBuilder(64);
        GetClassName(window, name, name.Capacity);
        try
        {
            using var process = Process.GetProcessById((int)pid);
            return ActionPolicy.RunsCommands(process.ProcessName, name.ToString() == "#32770");
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { return true; } // unknown: ask
    }
}
