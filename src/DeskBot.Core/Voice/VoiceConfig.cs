namespace DeskBot.Core.Voice;

public enum VoicePhase
{
    Off,
    Connecting,
    Listening,
    Speaking,
    /// <summary>The robot is using the mouse and keyboard.</summary>
    Working,
    /// <summary>The robot waits for Allow or Deny.</summary>
    Asking,
}

public static class VoiceConfig
{
    public const string DefaultLiveModel = "gemini-3.8-live";
    public const string DefaultComputerModel = "gemini-3.8-flash";
    public const string DefaultVoice = "Puck";
    public const string DefaultHotkey = "Ctrl+Alt+V";

    public const int InputRate = 16_000;
    public const int OutputRate = 24_000;
    /// <summary>1280 samples at 16 kHz.</summary>
    public const int ChunkMilliseconds = 80;
    /// <summary>The microphone level above which someone is probably speaking.</summary>
    public const double SpeechLevel = 0.15;
    public static readonly TimeSpan SilenceTimeout = TimeSpan.FromSeconds(8);
    /// <summary>Protects the quota when a noisy room keeps the session alive.</summary>
    public static readonly TimeSpan MaxTalk = TimeSpan.FromSeconds(180);
}

/// <summary>Ends a conversation after silence or after the maximum length. Time spent on a computer task does not count.</summary>
public sealed class VoiceTimeout
{
    private DateTimeOffset _last, _lastTick;
    private TimeSpan _talk;

    public void Start(DateTimeOffset now)
    {
        _last = _lastTick = now;
        _talk = TimeSpan.Zero;
    }

    /// <summary>Someone spoke.</summary>
    public void Activity(DateTimeOffset now) => _last = now;

    /// <returns>True when the session should end.</returns>
    public bool Tick(DateTimeOffset now, bool working)
    {
        if (working) _last = now;
        else _talk += now - _lastTick;
        _lastTick = now;
        return now - _last >= VoiceConfig.SilenceTimeout || _talk >= VoiceConfig.MaxTalk;
    }
}

/// <summary>Loudness of 16-bit PCM as 0..1, smoothed so the eyes follow words and not single samples.</summary>
public sealed class VoiceLevelMeter
{
    public const double AttackSeconds = 0.04;
    public const double ReleaseSeconds = 0.16;
    /// <summary>Normal speech has an RMS around 0.1 to 0.2 of full scale.</summary>
    private const double Gain = 5;

    public double Level { get; private set; }

    public double Add(ReadOnlySpan<byte> pcm, int sampleRate)
    {
        var samples = pcm.Length / 2;
        if (samples == 0) return Level;
        double sum = 0;
        for (var i = 0; i < samples; i++)
        {
            double s = (short)(pcm[2 * i] | (pcm[2 * i + 1] << 8)) / 32768.0;
            sum += s * s;
        }
        var target = Math.Min(1, Math.Sqrt(sum / samples) * Gain);
        var seconds = (double)samples / sampleRate;
        Level += (target - Level) * (1 - Math.Exp(-seconds / (target > Level ? AttackSeconds : ReleaseSeconds)));
        return Level;
    }

    public void Reset() => Level = 0;
}
