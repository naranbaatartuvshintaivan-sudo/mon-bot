using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using DeskBot.Core.Activity;
using DeskBot.Core.Companion;
using DeskBot.Core.Expressions;
using DeskBot.Core.Island;
using DeskBot.Core.Monitoring;
using DeskBot.Core.Settings;

namespace DeskBot.Core.Tests;

/// <summary>
/// Compares the C# numbers with the Swift source itself, so a change on macOS fails here instead of drifting silently.
/// Paths are relative to macos/Sources.
/// </summary>
public class ParityTests
{
    private const string Core = "DeskBotCore/";
    private const string Services = "DeskBot/Services/";

    private static string Swift(string file, [CallerFilePath] string here = "") =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "macos", "Sources", file));

    /// <summary>The value of "let name = value" or "var name = value". Understands products such as 5 * 60.</summary>
    private static double SwiftNumber(string file, string name)
    {
        var m = Regex.Match(Swift(file), $@"\b(?:let|var) {name}(?:: \w+)? = ([\d._ */]+)");
        Assert.True(m.Success, $"{name} not found in {file}");
        return m.Groups[1].Value.Split('*').Aggregate(1.0, (p, f) => p * Number(f));
    }

    private static double Number(string s) => double.Parse(s.Replace("_", "").Trim(), CultureInfo.InvariantCulture);

    public static TheoryData<string, string, double> Constants => new()
    {
        { Core + "FaceAnimator.swift", "transitionSeconds", FaceAnimator.TransitionSeconds },
        { Core + "FaceAnimator.swift", "maxFrameDt", FaceAnimator.MaxFrameDt },
        { Core + "FaceAnimator.swift", "maxIdleFrameDt", FaceAnimator.MaxIdleFrameDt },
        { Core + "FaceAnimator.swift", "lookRate", FaceAnimator.LookRate },
        { Core + "FaceAnimator.swift", "reducedLookRate", FaceAnimator.ReducedLookRate },
        { Core + "FaceAnimator.swift", "reducedLookScale", FaceAnimator.ReducedLookScale },
        { Core + "FaceAnimator.swift", "lookRange", FaceAnimator.LookRange },
        { Core + "FaceAnimator.swift", "noticeRadius", FaceAnimator.NoticeRadius },
        { Core + "FaceAnimator.swift", "noticeRate", FaceAnimator.NoticeRate },
        { Core + "FaceAnimator.swift", "cursorFreshSeconds", FaceAnimator.CursorFreshSeconds },
        { Core + "FaceAnimator.swift", "clickPulseDecay", FaceAnimator.ClickPulseDecay },
        { Core + "FaceAnimator.swift", "lookSettle", FaceAnimator.LookSettle },
        { Core + "FaceAnimator.swift", "noticeSettle", FaceAnimator.NoticeSettle },
        { Core + "BlinkScheduler.swift", "duration", BlinkScheduler.Duration },
        { Core + "BlinkScheduler.swift", "doubleBlinkChance", BlinkScheduler.DoubleBlinkChance },
        { Core + "BlinkScheduler.swift", "doubleBlinkDelay", BlinkScheduler.DoubleBlinkDelay },
        { Core + "BlinkScheduler.swift", "minInterval", BlinkScheduler.MinInterval },
        { Core + "BlinkScheduler.swift", "intervalSpread", BlinkScheduler.IntervalSpread },
        { Core + "BlinkScheduler.swift", "sleepyMultiplier", BlinkScheduler.SleepyMultiplier },
        { Core + "BlinkScheduler.swift", "nextBlink", new BlinkScheduler().NextBlink },
        { Core + "ExpressionStateMachine.swift", "minHold", new ExpressionStateMachine().MinHold.TotalSeconds },
        { Core + "IslandMode.swift", "alertBarHeight", IslandSizing.AlertBarHeight },
        { Core + "IslandMode.swift", "delay", IslandVisibilityPolicy.Delay.TotalSeconds },
        { Core + "IslandMode.swift", "peek", IslandVisibilityPolicy.Peek },
        { Core + "IslandMode.swift", "sideMargin", IslandVisibilityPolicy.SideMargin },
        { Core + "IslandMode.swift", "edgeMargin", IslandVisibilityPolicy.EdgeMargin },
        { Core + "IslandMode.swift", "centerThreshold", IslandPlacement.CenterSnap },
        { Core + "IslandMode.swift", "topThreshold", IslandPlacement.TopSnap },
        { Core + "IslandMode.swift", "growSeconds", IslandEasing.GrowSeconds },
        { Core + "IslandMode.swift", "shrinkSeconds", IslandEasing.ShrinkSeconds },
        { Core + "IslandMode.swift", "backAmplitude", IslandEasing.BackAmplitude },
        { Core + "ActivityLogic.swift", "checkSeconds", ClipboardPolicy.CheckDuration.TotalSeconds },
        { Core + "ActivityLogic.swift", "timeout", PendingLaunches.Timeout.TotalSeconds },
        { Core + "ControlCenterLogic.swift", "lowBatteryPercent", BatteryState.LowPercent },
        { Core + "AppSettings.swift", "currentSchema", AppSettings.CurrentSchema },
        { Services + "CompanionBrain.swift", "idleSleepSeconds", CompanionReactions.IdleSleep.TotalSeconds },
        { Services + "CompanionBrain.swift", "cursorHoldSeconds", CompanionReactions.CursorHold.TotalSeconds },
        { Services + "CompanionBrain.swift", "previewSeconds", CompanionReactions.PreviewDuration.TotalSeconds },
        { Services + "CompanionBrain.swift", "clickSeconds", CompanionReactions.ClickDuration.TotalSeconds },
        { Services + "CompanionBrain.swift", "busyMinSeconds", CompanionReactions.BusyMinimum.TotalSeconds },
    };

    [Theory]
    [MemberData(nameof(Constants))]
    public void Constant_matches_swift(string file, string name, double windows) =>
        Assert.Equal(SwiftNumber(file, name), windows, 9);

    [Fact]
    public void Copy_throttle_matches_swift() =>
        Assert.Contains($"ReactionThrottle(minInterval: {ClipboardPolicy.Throttle.TotalSeconds.ToString(CultureInfo.InvariantCulture)})",
            Swift(Services + "ActivityWatcher.swift"));

    [Fact]
    public void Partial_download_extensions_match_swift()
    {
        var list = Regex.Match(Swift(Core + "ActivityLogic.swift"), @"partialExtensions: Set<String> = \[(.*?)\]").Groups[1].Value;
        Assert.Equal(Regex.Matches(list, "\"(\\w+)\"").Select(m => "." + m.Groups[1].Value).Order(),
            DownloadFiles.PartialExtensions.Order());
    }

    // Speaking and the Voice source come from the voice design; the macOS code for them was never pushed.
    [Fact]
    public void Expression_priorities_match_swift()
    {
        var swift = Regex.Matches(Swift(Core + "RobotExpression.swift"), @"case (\w+) = (\d+)")
            .ToDictionary(m => m.Groups[1].Value, m => int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture), StringComparer.OrdinalIgnoreCase);
        Assert.Equal(swift.OrderBy(p => p.Value).Select(p => (p.Key.ToUpperInvariant(), p.Value)),
            Enum.GetValues<ExpressionSource>().Where(s => s != ExpressionSource.Voice).Order().Select(s => (s.ToString().ToUpperInvariant(), (int)s)));
    }

    [Fact]
    public void Expressions_themes_and_shapes_match_swift()
    {
        var swift = Regex.Matches(Swift(Core + "RobotExpression.swift"), "case \\w+ = \"(\\w+)\"").Select(m => m.Groups[1].Value);
        Assert.Equal(swift, [.. Enum.GetNames<Expression>().Where(n => n != nameof(Expression.Speaking)), .. Enum.GetNames<FaceTheme>(), .. Enum.GetNames<EyeShape>()]);
    }

    [Fact]
    public void Face_library_matches_swift()
    {
        var source = Swift(Core + "FaceParameters.swift");
        var body = source[source.IndexOf("parameters(for e:", StringComparison.Ordinal)..];
        var cases = Regex.Matches(body, @"case \.(\w+):(.*?)(?=case \.|\z)", RegexOptions.Singleline);
        Assert.Equal(Enum.GetValues<Expression>().Length - 1, cases.Count); // Speaking

        foreach (Match c in cases)
        {
            var name = c.Groups[1].Value;
            object expected = FaceLibrary.For(Expression.Idle); // Idle is the neutral face
            foreach (Match set in Regex.Matches(c.Groups[2].Value, @"\$0\.(\w+) = (\[[^\]]*\]|[^;}\s]+)"))
            {
                var property = typeof(FaceParameters).GetProperties()
                    .Single(p => p.Name.Equals(set.Groups[1].Value, StringComparison.OrdinalIgnoreCase));
                property.SetValue(expected, Value(property.Name, set.Groups[2].Value));
            }
            Assert.Equal((FaceParameters)expected, FaceLibrary.For(Enum.Parse<Expression>(name, ignoreCase: true)));
        }

        static object Value(string property, string text) => property switch
        {
            nameof(FaceParameters.SemanticColor) => text == "red" ? FaceLibrary.Red : text == "amber" ? FaceLibrary.Amber : throw new FormatException(text),
            nameof(FaceParameters.Overlay) => Regex.Matches(text, @"\.(\w+)")
                .Aggregate(FaceOverlay.None, (o, m) => o | Enum.Parse<FaceOverlay>(m.Groups[1].Value, ignoreCase: true)),
            _ => Number(text),
        };
    }

    [Fact]
    public void Setting_defaults_and_ranges_match_swift()
    {
        var source = Swift(Core + "AppSettings.swift");
        var defaults = new AppSettings();
        var compared = 0;
        foreach (Match m in Regex.Matches(source, @"public var (\w+) = (true|false|[\d._]+)"))
        {
            var name = m.Groups[1].Value == "startAtLogin" ? nameof(AppSettings.StartWithWindows) : m.Groups[1].Value;
            var property = typeof(AppSettings).GetProperties().Single(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            var actual = property.GetValue(defaults);
            if (actual is bool b) Assert.Equal(m.Groups[2].Value == "true", b);
            else Assert.Equal(Number(m.Groups[2].Value), Convert.ToDouble(actual, CultureInfo.InvariantCulture));
            compared++;
        }
        Assert.Equal(29, compared); // fails when macOS adds a setting

        foreach (Match m in Regex.Matches(source, @"(\w+) = clamp\(\1, ([\d.-]+), (\d[\d.]*)\)"))
        {
            var property = typeof(AppSettings).GetProperties().Single(p => p.Name.Equals(m.Groups[1].Value, StringComparison.OrdinalIgnoreCase));
            Assert.Equal(Number(m.Groups[2].Value), Sanitized(-1e9));
            Assert.Equal(Number(m.Groups[3].Value), Sanitized(1e9));

            double Sanitized(double raw)
            {
                var s = new AppSettings();
                property.SetValue(s, raw);
                return (double)property.GetValue(s.Sanitize())!;
            }
        }
    }
}
