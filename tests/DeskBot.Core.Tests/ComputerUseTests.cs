using System.Text.Json.Nodes;
using DeskBot.Core.Computer;
using DeskBot.Core.Geometry;

namespace DeskBot.Core.Tests;

public class ComputerActionTests
{
    private static ComputerAction? Parse(string name, string args) => ComputerAction.Parse(name, (JsonObject)JsonNode.Parse(args)!, out _);

    [Fact]
    public void Reads_mouse_steps()
    {
        Assert.Equal(new ComputerAction.Click(new Vec2(500, 250)), Parse("click", """{"x":500,"y":250,"intent":"open"}"""));
        Assert.Equal(new ComputerAction.Click(new Vec2(1, 2), MouseButton.Right), Parse("right_click", """{"x":1,"y":2}"""));
        Assert.Equal(new ComputerAction.Click(new Vec2(1, 2), Count: 3), Parse("triple_click", """{"x":1,"y":2}"""));
        Assert.Equal(new ComputerAction.Drag(new Vec2(1, 2), new Vec2(3, 4)), Parse("drag_and_drop", """{"start_x":1,"start_y":2,"end_x":3,"end_y":4}"""));
        Assert.Equal(new ComputerAction.Scroll(new Vec2(5, 5), 0, 300), Parse("scroll", """{"x":5,"y":5,"direction":"down"}"""));
    }

    [Fact]
    public void Reads_keyboard_steps()
    {
        Assert.Equal(new ComputerAction.TypeText("Сайн уу", true), Parse("type", """{"text":"Сайн уу","press_enter":true}"""));
        Assert.Equal([0x11, 0x53], Assert.IsType<ComputerAction.Keys>(Parse("hotkey", """{"keys":["Control","s"]}""")).Codes);
        Assert.Equal([0x5B, 0x44], Assert.IsType<ComputerAction.Keys>(Parse("press_key", """{"key":"Meta+D"}""")).Codes);
        Assert.Equal([0x74], Assert.IsType<ComputerAction.Keys>(Parse("press_key", """{"key":"F5"}""")).Codes);
        Assert.Equal([0x6B], KeyNames.Chord(["+"]));
        Assert.Null(KeyNames.Chord(["Nonsense"]));
    }

    [Theory]
    [InlineData("click", "{}")]
    [InlineData("type", """{"text":""}""")]
    [InlineData("scroll", """{"direction":"sideways"}""")]
    [InlineData("open_app", """{"app_name":"x"}""")]
    [InlineData("navigate", """{"url":"file:///C:/Windows/System32/calc.exe"}""")]
    [InlineData("navigate", """{"url":"javascript://x/%0aalert(1)"}""")]
    [InlineData("navigate", """{"url":"ms-settings://x"}""")]
    [InlineData("navigate", """{"url":"https://user:pw@example.com"}""")]
    public void Refuses_bad_steps(string name, string args) => Assert.Null(Parse(name, args));

    [Fact]
    public void Adds_https_to_a_plain_address() =>
        Assert.Equal("https://youtube.com/", ComputerAction.WebAddress("youtube.com")!.AbsoluteUri);

    [Fact]
    public void Grid_maps_to_a_monitor_left_of_the_primary_one()
    {
        var map = new ScreenMap(new RectD(-2560, 100, 2560, 1440));
        Assert.Equal((-2560, 100), map.ToPixels(new Vec2(0, 0)));
        Assert.Equal((-1280, 820), map.ToPixels(new Vec2(500, 500)));
        Assert.Equal((-1, 1539), map.ToPixels(new Vec2(5000, 5000))); // never on another monitor
    }
}

public class ActionPolicyTests
{
    private static readonly ComputerAction Enter = new ComputerAction.Keys([KeyNames.Enter]);

    [Fact]
    public void Commands_always_need_permission()
    {
        Assert.True(ActionPolicy.RunsCommands("WindowsTerminal", false));
        Assert.True(ActionPolicy.RunsCommands("explorer", true)); // the Run box
        Assert.False(ActionPolicy.RunsCommands("explorer", false));
        Assert.False(ActionPolicy.RunsCommands("notepad", true));
        Assert.NotNull(ActionPolicy.NeedsApproval(new ComputerAction.TypeText("del *", false), true));
        Assert.NotNull(ActionPolicy.NeedsApproval(Enter, true));
        Assert.Null(ActionPolicy.NeedsApproval(new ComputerAction.TypeText("hello", true), false));
        Assert.Null(ActionPolicy.NeedsApproval(Enter, false));
    }

    [Fact]
    public void Permanent_delete_needs_permission_everywhere() =>
        Assert.NotNull(ActionPolicy.NeedsApproval(new ComputerAction.Keys([KeyNames.Shift, KeyNames.Delete]), false));
}

public class ComputerProtocolTests
{
    private const string Turn = """
        {"candidates":[{"finishReason":"STOP","content":{"role":"model","parts":[
          {"text":"private","thought":true},
          {"thoughtSignature":"abc","functionCall":{"id":"f1","name":"click","args":{"x":10,"y":20,"intent":"Send","safety_decision":{"decision":"require_confirmation","explanation":"Sends a message"}}}},
          {"functionCall":{"name":"wait","args":{}}}]}}]}
        """;

    [Fact]
    public void Reads_calls_and_keeps_the_turn_unchanged()
    {
        var turn = ComputerProtocol.ParseTurn(Turn);
        Assert.Equal("", turn.Text); // thoughts are not an answer
        Assert.Equal(("f1", "Send", "Sends a message", true), (turn.Calls[0].Id, turn.Calls[0].Intent, turn.Calls[0].Explanation, turn.Calls[0].NeedsConfirmation));
        Assert.False(turn.Calls[1].NeedsConfirmation);
        Assert.Contains("thoughtSignature", turn.Content!.ToJsonString());
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("regular", false)]
    [InlineData("something_new", true)]
    public void Unknown_decisions_ask_the_user(string decision, bool asks) =>
        Assert.Equal(asks, new ComputerCall(null, "click", [], "", decision, "").NeedsConfirmation);

    [Fact]
    public void Permission_is_reported_only_when_given()
    {
        var call = ComputerProtocol.ParseTurn(Turn).Calls[0];
        Assert.True((bool)ComputerProtocol.Result(call, null, true)["response"]!["safety_acknowledgement"]!);
        Assert.Null(ComputerProtocol.Result(call, "x", false)["response"]!["safety_acknowledgement"]);
    }

    [Fact]
    public void Old_screenshots_leave_the_history()
    {
        var contents = new JsonArray(ComputerProtocol.FirstTurn("task", [1]));
        for (var i = 0; i < 6; i++)
            contents.Add(ComputerProtocol.ResultTurn([ComputerProtocol.Result(new(null, "wait", [], "", "", ""), null, false)], [2]));
        ComputerProtocol.DropOldScreenshots(contents);
        Assert.Equal(ComputerProtocol.KeepScreenshots, contents.Skip(1).Count(c => c!["parts"]![0]!["functionResponse"]!["parts"] is not null));
        Assert.NotNull(contents[0]!["parts"]![1]!["inlineData"]);
    }

    [Fact]
    public void Reads_the_error_message_and_survives_other_bodies()
    {
        Assert.Equal("API key not valid.", ComputerProtocol.ErrorText("""{"error":{"message":"API key not valid."}}"""));
        Assert.Equal("", ComputerProtocol.ErrorText("<html>"));
    }

    [Fact]
    public void An_answer_without_candidates_is_an_empty_turn() => Assert.Empty(ComputerProtocol.ParseTurn("{}").Calls);
}
