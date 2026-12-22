using System;
using DeskBot.Core.Voice;
using NAudio.Wave;

namespace DeskBot.App.Services.Voice;

/// <summary>Microphone in, speaker out. Exists only while a session runs, so the microphone is closed at any other time.</summary>
internal sealed class VoiceAudio : IDisposable
{
    /// <summary>After the last sound the room still echoes for a moment.</summary>
    private static readonly TimeSpan EchoTail = TimeSpan.FromMilliseconds(350);

    private readonly WaveIn _mic = new()
    {
        WaveFormat = new WaveFormat(VoiceConfig.InputRate, 16, 1),
        BufferMilliseconds = VoiceConfig.ChunkMilliseconds,
    };
    // Speech arrives faster than it is played, so the queue must hold a long answer.
    private readonly BufferedWaveProvider _queue = new(new WaveFormat(VoiceConfig.OutputRate, 16, 1), TimeSpan.FromMinutes(3))
    {
        DiscardOnBufferOverflow = true,
    };
    private readonly WaveOut _speaker = new() { BufferMilliseconds = 60, NumberOfBuffers = 3 };
    private readonly VoiceLevelMeter _micMeter = new(), _voiceMeter = new();
    private long _speakingUntil;

    /// <summary>A chunk for the server, on an audio thread.</summary>
    public event Action<byte[]>? Captured;
    /// <summary>The microphone was unplugged or taken away, on an audio thread.</summary>
    public event Action? Failed;

    public double MicLevel { get; private set; }
    public double VoiceLevel { get; private set; }

    /// <summary>The robot is audible. Windows gives no echo cancelling here, so meanwhile the server hears silence.</summary>
    public bool IsSpeaking => _queue.BufferedBytes > 0 || Environment.TickCount64 < _speakingUntil;

    public void Start()
    {
        if (WaveIn.DeviceCount == 0) throw new GeminiException("Микрофон олдсонгүй. Микрофоноо холбоод дахин дар.");
        try
        {
            _speaker.Init(new Tap(_queue, OnPlayed));
            _speaker.Play();
            _mic.DataAvailable += OnMic;
            _mic.RecordingStopped += (_, e) => { if (e.Exception is not null) Failed?.Invoke(); };
            _mic.StartRecording();
        }
        catch (NAudio.MmException)
        {
            throw new GeminiException("Микрофон эсвэл чанга яригч нээгдсэнгүй. Windows Settings → Privacy → Microphone зөвшөөрлөө шалга.");
        }
    }

    public void Play(byte[] pcm) => _queue.AddSamples(pcm);

    public void Flush()
    {
        _queue.ClearBuffer();
        _speakingUntil = 0;
    }

    private void OnMic(object? sender, WaveInEventArgs e)
    {
        var chunk = new byte[e.BytesRecorded];
        if (IsSpeaking)
        {
            _micMeter.Reset(); // zeros keep the stream and the server's speech detection running
        }
        else
        {
            Buffer.BlockCopy(e.Buffer, 0, chunk, 0, chunk.Length);
            _micMeter.Add(chunk, VoiceConfig.InputRate);
        }
        MicLevel = _micMeter.Level;
        Captured?.Invoke(chunk);
    }

    private void OnPlayed(ReadOnlySpan<byte> pcm, bool sound)
    {
        VoiceLevel = _voiceMeter.Add(pcm, VoiceConfig.OutputRate);
        if (sound) _speakingUntil = Environment.TickCount64 + _speaker.BufferMilliseconds * _speaker.NumberOfBuffers + (long)EchoTail.TotalMilliseconds;
    }

    public void Dispose()
    {
        _mic.DataAvailable -= OnMic;
        _mic.Dispose();
        _speaker.Dispose();
    }

    /// <summary>Measures what the sound card really takes, so the eyes match the sound.</summary>
    private sealed class Tap(BufferedWaveProvider source, TapHandler played) : IWaveProvider
    {
        public WaveFormat WaveFormat => source.WaveFormat;

        public int Read(Span<byte> buffer)
        {
            var sound = source.BufferedBytes > 0;
            var read = source.Read(buffer);
            played(buffer[..read], sound);
            return read;
        }
    }

    private delegate void TapHandler(ReadOnlySpan<byte> pcm, bool sound);
}
