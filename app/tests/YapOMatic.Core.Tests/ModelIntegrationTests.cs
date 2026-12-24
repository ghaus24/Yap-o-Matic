using YapOMatic.Core;

namespace YapOMatic.Core.Tests;

/// <summary>
/// Skipped (not passed) when the model files aren't in the download folder (run the app once), or in
/// the folder named by YAPOMATIC_TEST_MODELS.
/// </summary>
public sealed class RequiresModelFactAttribute : FactAttribute
{
    public RequiresModelFactAttribute(string file)
    {
        if (file == TestFiles.WhisperName) file = TestFiles.Whisper;
        if (TestFiles.Model(file) is null)
            Skip = $"{file} not found in {Downloads.ModelsFolder} (run the app once to download it).";
    }
}

static class TestFiles
{
    /// <summary>The models folder holding <paramref name="file"/>: YAPOMATIC_TEST_MODELS, else the download folder.</summary>
    public static string? ModelsDirectory(string file) =>
        Environment.GetEnvironmentVariable("YAPOMATIC_TEST_MODELS") is { Length: > 0 } extra && ModelLocator.FindModelsDirectory(extra, file) is { } d
            ? d
            : ModelLocator.FindModelsDirectory(null, file);

    public static string? Model(string file) => ModelsDirectory(file) is { } dir ? Path.Combine(dir, file) : null;

    /// <summary>What a test asks RequiresModelFact for to get Whisper.</summary>
    public const string WhisperName = "whisper";

    /// <summary>The Whisper file that's there: the app's 8-bit one, or the full-size one from before 0.47.0.</summary>
    public static string Whisper => Downloads.WhisperFile(Downloads.LargeModel.Files[0], f => ModelsDirectory(f) is not null);

    /// <summary>Test speech (app/tests/YapOMatic.Core.Tests/audio; xavius.wav is a copy of a developer tool's clip).</summary>
    public static string Wav(string name) => Find(Path.Combine("app", "tests", "YapOMatic.Core.Tests", "audio", name));

    static string Find(string repoPath)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            var p = Path.Combine(dir.FullName, repoPath);
            if (File.Exists(p)) return p;
        }
        throw new FileNotFoundException(repoPath);
    }
}

public class ModelIntegrationTests
{
    // guild.wav (Windows TTS): speech 0.2–3.0 s, an ~830 ms sentence pause, speech 3.9–7.3 s.
    static (EndpointResult Result, int EndMs, EndpointDetector D) RunClip(int silenceTimeoutMs)
    {
        var speech = DebugRecordings.ReadWav(TestFiles.Wav("guild.wav"));
        // 0.5 s silence + clip + 1.5 s silence, like a real dictation.
        var audio = new float[8000].Concat(speech).Concat(new float[24000]).ToArray();

        using var vad = new SileroVad(TestFiles.Model("silero_vad.onnx")!);
        var d = new EndpointDetector(new EndpointOptions(SilenceTimeoutMs: silenceTimeoutMs));
        var result = EndpointResult.Continue;
        var frames = 0;
        for (var i = 0; i + SileroVad.FrameSamples <= audio.Length && result == EndpointResult.Continue; i += SileroVad.FrameSamples)
        {
            result = d.Push(vad.Process(audio.AsSpan(i, SileroVad.FrameSamples)));
            frames++;
        }
        return (result, frames * 32, d);
    }

    [RequiresModelFact("silero_vad.onnx")]
    public void Silero_finds_whole_utterance_with_longer_timeout()
    {
        var (result, endMs, d) = RunClip(silenceTimeoutMs: 1200);
        Assert.Equal(EndpointResult.EndOfSpeech, result);
        Assert.InRange(d.FirstSpeechFrame * 32, 400, 900);          // speech starts ~0.5 s in
        Assert.True(d.SpeechMs > 5000, $"speech {d.SpeechMs} ms");  // nearly all of it
        Assert.InRange(endMs, 500 + 7300 + 1100, 500 + 7300 + 1400); // ~1.2 s after last word
    }

    [RequiresModelFact("silero_vad.onnx")]
    public void Silero_with_800ms_timeout_ends_at_the_sentence_pause()
    {
        var (result, endMs, _) = RunClip(silenceTimeoutMs: 800);
        Assert.Equal(EndpointResult.EndOfSpeech, result);
        Assert.InRange(endMs, 500 + 3000 + 700, 500 + 3900); // inside the ~830 ms pause
    }

    [RequiresModelFact("silero_vad.onnx")]
    public void Silero_ignores_silence_and_tone()
    {
        using var vad = new SileroVad(TestFiles.Model("silero_vad.onnx")!);
        var tone = Enumerable.Range(0, 16000).Select(i => 0.25f * MathF.Sin(2 * MathF.PI * 660 * i / 16000)).ToArray();
        var audio = new float[16000].Concat(tone).ToArray();
        var max = 0f;
        for (var i = 0; i + 512 <= audio.Length; i += 512)
            max = Math.Max(max, vad.Process(audio.AsSpan(i, 512)));
        Assert.True(max < 0.5f, $"max speech probability {max}");
    }

    [RequiresModelFact(TestFiles.WhisperName)]
    public async Task Whisper_transcribes_test_clip()
    {
        using var t = Transcriber.Load(new TranscriberOptions(
            TestFiles.Model(TestFiles.Whisper)!, UseGpu: true, "en", []));
        var segments = await t.TranscribeAsync(DebugRecordings.ReadWav(TestFiles.Wav("guild.wav")));
        var text = TranscriptFilter.Clean(segments, []);
        Assert.Contains("Blackrock Depths", text);
        Assert.Contains("Molten Core", text);
    }

    [RequiresModelFact(TestFiles.WhisperName)]
    public async Task Whisper_speech_language_changes_without_reloading()
    {
        using var t = Transcriber.Load(new TranscriberOptions(
            TestFiles.Model(TestFiles.Whisper)!, UseGpu: true, "de", []));
        Assert.Equal("de", t.Language);
        await t.SetLanguageAsync("en");
        Assert.Equal("en", t.Language);
        var text = TranscriptFilter.Clean(await t.TranscribeAsync(DebugRecordings.ReadWav(TestFiles.Wav("guild.wav"))), []);
        Assert.Contains("Molten Core", text); // English again after starting in German
    }
}
