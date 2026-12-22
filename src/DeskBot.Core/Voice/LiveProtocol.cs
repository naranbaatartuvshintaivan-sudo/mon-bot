using System.Text.Json;
using System.Text.Json.Nodes;

namespace DeskBot.Core.Voice;

public sealed record LiveToolCall(string Id, string Name, JsonObject Args);

/// <summary>One server message, reduced to what the app needs. A message can carry several of these at once.</summary>
public sealed record LiveMessage
{
    public bool SetupComplete { get; init; }
    /// <summary>PCM chunks: 16-bit, 24 kHz, mono.</summary>
    public IReadOnlyList<byte[]> Audio { get; init; } = [];
    public string UserText { get; init; } = "";
    public string RobotText { get; init; } = "";
    /// <summary>The user spoke over the robot: drop the audio that has not been played.</summary>
    public bool Interrupted { get; init; }
    public bool TurnComplete { get; init; }
    public IReadOnlyList<LiveToolCall> ToolCalls { get; init; } = [];
    public IReadOnlyList<string> CancelledCalls { get; init; } = [];
}

/// <summary>
/// JSON messages of the Gemini Live WebSocket API (v1beta BidiGenerateContent).
/// Reference: https://ai.google.dev/api/live
/// </summary>
public static class LiveProtocol
{
    /// <summary>The key goes into the x-goog-api-key header, never into the address, so it cannot end up in a log.</summary>
    public const string Endpoint =
        "wss://generativelanguage.googleapis.com/ws/google.ai.generativelanguage.v1beta.GenerativeService.BidiGenerateContent";

    public static string Setup(string model, string voice, string instructions, JsonArray tools) => new JsonObject
    {
        ["setup"] = new JsonObject
        {
            ["model"] = "models/" + model,
            ["generationConfig"] = new JsonObject
            {
                ["responseModalities"] = new JsonArray("AUDIO"),
                ["speechConfig"] = new JsonObject
                {
                    ["voiceConfig"] = new JsonObject { ["prebuiltVoiceConfig"] = new JsonObject { ["voiceName"] = voice } },
                },
            },
            ["systemInstruction"] = new JsonObject { ["parts"] = new JsonArray(new JsonObject { ["text"] = instructions }) },
            ["tools"] = new JsonArray(new JsonObject { ["functionDeclarations"] = tools }),
            ["inputAudioTranscription"] = new JsonObject(),
            ["outputAudioTranscription"] = new JsonObject(),
        },
    }.ToJsonString();

    public static string Audio(ReadOnlySpan<byte> pcm) => new JsonObject
    {
        ["realtimeInput"] = new JsonObject
        {
            ["audio"] = new JsonObject
            {
                ["data"] = Convert.ToBase64String(pcm),
                ["mimeType"] = $"audio/pcm;rate={VoiceConfig.InputRate}",
            },
        },
    }.ToJsonString();

    public static string ToolResponse(string id, string name, JsonObject response) => new JsonObject
    {
        ["toolResponse"] = new JsonObject
        {
            ["functionResponses"] = new JsonArray(new JsonObject { ["id"] = id, ["name"] = name, ["response"] = response }),
        },
    }.ToJsonString();

    /// <summary>Unknown fields are ignored. Returns null for something that is not a JSON object.</summary>
    public static LiveMessage? Parse(ReadOnlySpan<byte> utf8)
    {
        JsonObject? root;
        try { root = JsonNode.Parse(utf8) as JsonObject; }
        catch (JsonException) { return null; }
        if (root is null) return null;

        var content = root["serverContent"] as JsonObject;
        var audio = new List<byte[]>();
        foreach (var part in Items(content?["modelTurn"]?["parts"]))
        {
            if (part["inlineData"] is JsonObject data && Text(data["mimeType"]).StartsWith("audio/pcm", StringComparison.Ordinal))
                audio.Add(Convert.FromBase64String(Text(data["data"])));
        }
        return new LiveMessage
        {
            SetupComplete = root.ContainsKey("setupComplete"),
            Audio = audio,
            UserText = Text((content?["inputTranscription"] as JsonObject)?["text"]),
            RobotText = Text((content?["outputTranscription"] as JsonObject)?["text"]),
            Interrupted = Flag(content?["interrupted"]),
            TurnComplete = Flag(content?["turnComplete"]),
            ToolCalls = Items((root["toolCall"] as JsonObject)?["functionCalls"])
                .Select(c => new LiveToolCall(Text(c["id"]), Text(c["name"]), c["args"] as JsonObject ?? new JsonObject())).ToList(),
            CancelledCalls = ((root["toolCallCancellation"] as JsonObject)?["ids"] as JsonArray ?? []).Select(Text).ToList(),
        };
    }

    private static IEnumerable<JsonObject> Items(JsonNode? array) => (array as JsonArray ?? []).OfType<JsonObject>();
    private static string Text(JsonNode? node) => node is JsonValue v && v.TryGetValue<string>(out var s) ? s : "";
    private static bool Flag(JsonNode? node) => node is JsonValue v && v.TryGetValue<bool>(out var b) && b;
}
