using System;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using DeskBot.Core.Computer;

namespace DeskBot.App.Services.Voice;

/// <summary>A problem the user can read and act on.</summary>
public sealed class GeminiException(string message) : Exception(message);

/// <summary>The plain HTTPS part of the Gemini API. The key travels in a header, never in an address.</summary>
internal static class GeminiApi
{
    public const string KeyHeader = "x-goog-api-key";
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(90) };

#if DEBUG
    /// <summary>Test server for development. Release builds always talk to Google.</summary>
    private static readonly string? TestServer = Environment.GetEnvironmentVariable("MONBOT_TEST_SERVER");
    private static string ModelsUrl => TestServer is null ? ComputerProtocol.BaseUrl : $"http://{TestServer}/models/";
    public static Uri LiveUrl => new(TestServer is null ? DeskBot.Core.Voice.LiveProtocol.Endpoint : $"ws://{TestServer}/live");
#else
    private static string ModelsUrl => ComputerProtocol.BaseUrl;
    public static Uri LiveUrl => new(DeskBot.Core.Voice.LiveProtocol.Endpoint);
#endif

    /// <summary>Asks for the model's description, which costs nothing. Throws when the key or the model is refused.</summary>
    public static async Task CheckAsync(string key, string model, CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, ModelsUrl + model);
        await SendAsync(request, key, ct);
    }

    public static async Task<ComputerTurn> GenerateAsync(string key, string model, JsonArray contents, CancellationToken ct)
    {
        var body = ComputerProtocol.Request(contents).ToJsonString();
        for (var attempt = 0; ; attempt++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, $"{ModelsUrl}{model}:generateContent")
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            };
            try { return ComputerProtocol.ParseTurn(await SendAsync(request, key, ct)); }
            catch (BusyException) when (attempt < 2) { await Task.Delay(TimeSpan.FromSeconds(2 + 3 * attempt), ct); }
        }
    }

    private sealed class BusyException(string message) : Exception(message);

    private static async Task<string> SendAsync(HttpRequestMessage request, string key, CancellationToken ct)
    {
        request.Headers.Add(KeyHeader, key);
        HttpResponseMessage response;
        try { response = await Http.SendAsync(request, ct); }
        catch (HttpRequestException) { throw new GeminiException("Интернэт холболтоо шалга."); }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested) { throw new GeminiException("Gemini хариулсангүй. Дахин оролд."); }

        using (response)
        {
            var body = await response.Content.ReadAsStringAsync(ct);
            if (response.IsSuccessStatusCode) return body;
            if (response.StatusCode is HttpStatusCode.ServiceUnavailable or HttpStatusCode.InternalServerError
                && request.Method == HttpMethod.Post) throw new BusyException("busy");
            throw new GeminiException(Explain((int)response.StatusCode, ComputerProtocol.ErrorText(body)));
        }
    }

    /// <summary>Works for HTTP errors and for the close reason of the WebSocket.</summary>
    public static string Explain(int status, string detail)
    {
        if (detail.Contains("API key", StringComparison.OrdinalIgnoreCase)) return "API key буруу байна. AI Studio-оос дахин хуулж тавь.";
        if (status == 429 || detail.Contains("quota", StringComparison.OrdinalIgnoreCase)) return "Gemini-ийн лимит дууссан. Түр хүлээ эсвэл AI Studio дээр billing-ээ шалга.";
        if (status == 403) return "Энэ key-д Gemini API-ийн эрх алга.";
        if (status == 404 || detail.Contains("not found", StringComparison.OrdinalIgnoreCase)) return "Gemini-ийн model олдсонгүй. MON BOT-ийг шинэчлэх хэрэгтэй.";
        return detail.Length > 0 ? $"Gemini: {(detail.Length > 140 ? detail[..140] + "…" : detail)}" : $"Gemini алдаа {status}.";
    }
}
