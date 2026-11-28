namespace YapOMatic.Core;

public enum EndpointResult
{
    Continue,
    /// <summary>Enough speech, followed by the silence timeout.</summary>
    EndOfSpeech,
    /// <summary>No real speech within the no-speech timeout (or max length).</summary>
    NoSpeech,
    /// <summary>Hit max recording length with speech present.</summary>
    MaxLength,
}

public sealed record EndpointOptions(
    int FrameMs = 32,
    float SpeechThreshold = 0.5f,
    int SilenceTimeoutMs = 800,
    int MinSpeechMs = 300,
    int NoSpeechTimeoutMs = 5000,
    int MaxRecordingMs = 30000)
{
    /// <summary>Probability below which a frame definitely counts as silence (hysteresis).</summary>
    public float SilenceThreshold => Math.Max(0.01f, SpeechThreshold - 0.15f);
}

/// <summary>
/// Decides when the user has finished speaking, from per-frame speech probabilities
/// (Silero VAD). Pure logic: no audio, no clocks — time is frame count × frame length.
/// </summary>
public sealed class EndpointDetector(EndpointOptions options)
{
    int _frames;
    int _speechFrames;
    int _firstSpeechFrame = -1;
    int _lastSpeechFrame = -1;
    bool _inSpeech;

    public EndpointOptions Options { get; } = options;

    public int ElapsedMs => _frames * Options.FrameMs;
    public int SpeechMs => _speechFrames * Options.FrameMs;
    public bool HasEnoughSpeech => SpeechMs >= Options.MinSpeechMs;

    /// <summary>Frame index where the current speech run started, or -1.</summary>
    public int FirstSpeechFrame => _firstSpeechFrame;

    /// <summary>Last frame index counted as speech, or -1.</summary>
    public int LastSpeechFrame => _lastSpeechFrame;

    public EndpointResult Push(float speechProbability)
    {
        var frame = _frames++;

        if (speechProbability >= Options.SpeechThreshold)
            _inSpeech = true;
        else if (speechProbability < Options.SilenceThreshold)
            _inSpeech = false;
        // In between: keep the previous state (hysteresis), so soft syllables don't split speech.

        if (_inSpeech)
        {
            _speechFrames++;
            _lastSpeechFrame = frame;
            if (_firstSpeechFrame < 0) _firstSpeechFrame = frame;
        }

        if (_firstSpeechFrame >= 0 && !_inSpeech)
        {
            var silenceMs = (frame - _lastSpeechFrame) * Options.FrameMs;
            if (silenceMs >= Options.SilenceTimeoutMs)
            {
                if (HasEnoughSpeech)
                    return EndpointResult.EndOfSpeech;

                // A blip (cough, click, keyboard) followed by silence: forget it, keep waiting.
                _speechFrames = 0;
                _firstSpeechFrame = -1;
                _lastSpeechFrame = -1;
            }
        }

        if (ElapsedMs >= Options.MaxRecordingMs)
            return HasEnoughSpeech ? EndpointResult.MaxLength : EndpointResult.NoSpeech;

        if (_firstSpeechFrame < 0 && ElapsedMs >= Options.NoSpeechTimeoutMs)
            return EndpointResult.NoSpeech;

        return EndpointResult.Continue;
    }
}
