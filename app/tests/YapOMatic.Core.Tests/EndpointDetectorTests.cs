using YapOMatic.Core;

namespace YapOMatic.Core.Tests;

public class EndpointDetectorTests
{
    // 32 ms frames: 800 ms silence = 25 frames, 300 ms min speech = ~10 frames.
    static EndpointDetector New() => new(new EndpointOptions());

    static EndpointResult Feed(EndpointDetector d, float p, int frames)
    {
        var r = EndpointResult.Continue;
        for (var i = 0; i < frames && r == EndpointResult.Continue; i++) r = d.Push(p);
        return r;
    }

    [Fact]
    public void Ends_after_speech_then_silence_timeout()
    {
        var d = New();
        Assert.Equal(EndpointResult.Continue, Feed(d, 0.0f, 10)); // leading silence
        Assert.Equal(EndpointResult.Continue, Feed(d, 0.9f, 40)); // ~1.3 s speech
        Assert.Equal(EndpointResult.Continue, Feed(d, 0.0f, 24)); // 768 ms: not yet
        Assert.Equal(EndpointResult.EndOfSpeech, d.Push(0.0f));   // 800 ms
        Assert.Equal(10, d.FirstSpeechFrame);
        Assert.Equal(49, d.LastSpeechFrame);
    }

    [Fact]
    public void Short_pause_does_not_end_dictation()
    {
        var d = New();
        Feed(d, 0.9f, 20);
        Assert.Equal(EndpointResult.Continue, Feed(d, 0.0f, 15)); // 480 ms pause
        Assert.Equal(EndpointResult.Continue, Feed(d, 0.9f, 20));
        Assert.Equal(EndpointResult.EndOfSpeech, Feed(d, 0.0f, 30));
        Assert.Equal(40 * 32, d.SpeechMs);
    }

    [Fact]
    public void Hysteresis_keeps_speech_through_middling_probabilities()
    {
        var d = New();
        Feed(d, 0.9f, 10);
        Feed(d, 0.4f, 10); // between silence (0.35) and speech (0.5) thresholds
        Assert.Equal(20 * 32, d.SpeechMs);
    }

    [Fact]
    public void Brief_blip_is_ignored_and_listening_continues()
    {
        var d = New();
        Feed(d, 0.9f, 3); // ~100 ms cough
        Assert.Equal(EndpointResult.Continue, Feed(d, 0.0f, 30));
        Assert.Equal(-1, d.FirstSpeechFrame);
        Assert.Equal(EndpointResult.Continue, Feed(d, 0.9f, 20));
        Assert.Equal(EndpointResult.EndOfSpeech, Feed(d, 0.0f, 30));
    }

    [Fact]
    public void Gives_up_when_nobody_speaks()
    {
        var d = New();
        var r = Feed(d, 0.0f, 1000);
        Assert.Equal(EndpointResult.NoSpeech, r);
        Assert.InRange(d.ElapsedMs, 5000, 5032);
    }

    [Fact]
    public void Stops_at_max_length_while_still_talking()
    {
        var d = New();
        var r = Feed(d, 0.9f, 2000);
        Assert.Equal(EndpointResult.MaxLength, r);
        Assert.InRange(d.ElapsedMs, 30000, 30032);
    }

    [Fact]
    public void Respects_custom_options()
    {
        var d = new EndpointDetector(new EndpointOptions(SilenceTimeoutMs: 320, MinSpeechMs: 64));
        Feed(d, 0.9f, 2);
        Assert.Equal(EndpointResult.EndOfSpeech, Feed(d, 0.0f, 10));
    }
}
