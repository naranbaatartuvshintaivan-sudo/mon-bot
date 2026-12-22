using System;
using System.Collections.Generic;
using System.IO;
using System.Net.WebSockets;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using DeskBot.Core.Voice;

namespace DeskBot.App.Services.Voice;

/// <summary>One Gemini Live connection. Sending is safe from any thread.</summary>
internal sealed class LiveClient : IDisposable
{
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(12);

    private readonly ClientWebSocket _socket = new();
    // Audio is worthless when it is late, so a stalled connection drops the oldest messages instead of piling them up.
    private readonly Channel<string> _outbox = Channel.CreateBounded<string>(
        new BoundedChannelOptions(100) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });

    public async Task ConnectAsync(string key, string setup, CancellationToken ct)
    {
        _socket.Options.SetRequestHeader(GeminiApi.KeyHeader, key);
        _socket.Options.CollectHttpResponseDetails = true;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(ConnectTimeout);
        try
        {
            await _socket.ConnectAsync(GeminiApi.LiveUrl, timeout.Token);
            await _socket.SendAsync(Encoding.UTF8.GetBytes(setup), WebSocketMessageType.Text, true, timeout.Token);
        }
        catch (Exception ex) when (ex is WebSocketException || (ex is OperationCanceledException && !ct.IsCancellationRequested))
        {
            throw new GeminiException((int)_socket.HttpStatusCode is >= 400 and var status
                ? GeminiApi.Explain(status, "") : "Gemini-тэй холбогдож чадсангүй. Интернэтээ шалга.");
        }
        _ = SendLoopAsync(ct);
    }

    public void Send(string json) => _outbox.Writer.TryWrite(json);

    /// <summary>Messages until the session is cancelled. Throws when the server ends it.</summary>
    public async IAsyncEnumerable<LiveMessage> ReceiveAsync([EnumeratorCancellation] CancellationToken ct)
    {
        var buffer = new byte[64 * 1024];
        using var message = new MemoryStream();
        while (true)
        {
            message.SetLength(0);
            ValueWebSocketReceiveResult part;
            do
            {
                try { part = await _socket.ReceiveAsync(buffer.AsMemory(), ct); }
                catch (WebSocketException) { throw new GeminiException("Холболт тасарлаа."); }
                if (part.MessageType == WebSocketMessageType.Close)
                    throw new GeminiException(_socket.CloseStatus == WebSocketCloseStatus.NormalClosure
                        ? "Gemini яриаг дуусгалаа." : GeminiApi.Explain((int)(_socket.CloseStatus ?? 0), _socket.CloseStatusDescription ?? ""));
                message.Write(buffer, 0, part.Count);
            }
            while (!part.EndOfMessage);

            // Google sends its JSON in binary frames.
            if (LiveProtocol.Parse(message.GetBuffer().AsSpan(0, (int)message.Length)) is { } parsed) yield return parsed;
        }
    }

    private async Task SendLoopAsync(CancellationToken ct)
    {
        try
        {
            await foreach (var json in _outbox.Reader.ReadAllAsync(ct).ConfigureAwait(false))
                await _socket.SendAsync(Encoding.UTF8.GetBytes(json), WebSocketMessageType.Text, true, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is OperationCanceledException or WebSocketException or ObjectDisposedException)
        {
            // The receive loop sees the same broken connection and reports it.
        }
    }

    public void Dispose()
    {
        _outbox.Writer.TryComplete();
        _socket.Dispose();
    }
}
