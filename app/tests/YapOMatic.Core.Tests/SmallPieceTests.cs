using YapOMatic.Core;

namespace YapOMatic.Core.Tests;

public class TranscriptFilterTests
{
    static readonly string[] Blocklist = new DictationSettings().HallucinationBlocklist.ToArray();

    [Fact]
    public void Joins_segments_and_trims() =>
        Assert.Equal("Guild, anyone up for keys?",
            TranscriptFilter.Clean([" Guild, anyone", " up for keys? "], Blocklist));

    [Fact]
    public void Strips_non_speech_annotations() =>
        Assert.Equal("lfm molten core",
            TranscriptFilter.Clean(["[BLANK_AUDIO] lfm (music) molten core *coughs*"], Blocklist));

    [Theory]
    [InlineData(" Thanks for watching!")]
    [InlineData("Thank you for watching.")]
    [InlineData(" you")]
    [InlineData("[BLANK_AUDIO]")]
    public void Drops_hallucinations(string text) =>
        Assert.Equal("", TranscriptFilter.Clean([text], Blocklist));

    [Fact]
    public void Keeps_blocklisted_phrase_inside_real_sentence() =>
        Assert.Equal("ty, thanks for watching my back",
            TranscriptFilter.Clean(["ty, thanks for watching my back"], Blocklist));

    [Fact]
    public void Keeps_thank_you() =>
        Assert.Equal("Thank you!", TranscriptFilter.Clean(["Thank you!"], Blocklist));
}

public class SpeechClipTests
{
    [Fact]
    public void Trims_to_speech_with_padding()
    {
        var samples = Enumerable.Range(0, 100).Select(i => (float)i).ToList();
        // frames of 10 samples, "sample rate" 100 → 300 ms preroll/tail = 30 samples
        var clip = SpeechClip.Extract(samples, firstSpeechFrame: 4, lastSpeechFrame: 5, frameSamples: 10, sampleRate: 100);
        Assert.Equal(10f, clip[0]);   // 40 - 30
        Assert.Equal(89f, clip[^1]);  // 60 + 30 - 1
    }

    [Fact]
    public void Clamps_to_bounds()
    {
        var samples = Enumerable.Range(0, 50).Select(i => (float)i).ToList();
        var clip = SpeechClip.Extract(samples, 0, 4, 10, 100);
        Assert.Equal(50, clip.Length);
    }

    [Fact]
    public void Returns_everything_when_no_speech_marked() =>
        Assert.Equal(5, SpeechClip.Extract([1, 2, 3, 4, 5], -1, -1, 10, 100).Length);
}

public class SettingsStoreTests
{
    static string TempPath() => Path.Combine(Path.GetTempPath(), "yapomatic-test-" + Guid.NewGuid(), "config.json");

    [Theory]
    // Before 0.14.0 "UseGpu": false kept Whisper off the graphics card; that's Parakeet now.
    [InlineData("""{ "Engine": "Whisper", "UseGpu": false, "CpuFallbackModel": "ggml-small.en.bin" }""", "Parakeet")]
    [InlineData("""{ "Engine": "Whisper beam 5", "usegpu": true, "CpuFallbackModel": "x.bin" }""", "Whisper beam 5")]
    public void Settings_of_the_processor_Whisper_are_retired(string json, string engine)
    {
        var path = TempPath();
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, json);
            Assert.Equal(engine, SettingsStore.TryLoad(path)!.Engine);
            var s = SettingsStore.LoadOrCreate(path);
            Assert.Equal(engine, s.Engine);
            Assert.Null(s.Unknown); // not reported as typos
            var text = File.ReadAllText(path);
            Assert.DoesNotContain("UseGpu", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("CpuFallbackModel", text);
        }
        finally { Directory.Delete(Path.GetDirectoryName(path)!, recursive: true); }
    }

    [Fact]
    public void Unknown_names_are_kept_and_any_letter_case_is_read()
    {
        var path = TempPath();
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, """{ "debugrecordings": true, "DebugRecordigns": true, "Future": { "A": 1 } }""");
            var s = SettingsStore.LoadOrCreate(path); // rewrites the file, as every load does
            Assert.True(s.DebugRecordings);
            Assert.Equal(["DebugRecordigns", "Future"], s.Unknown!.Keys.Order());
            var text = File.ReadAllText(path);
            Assert.Contains("\"DebugRecordings\": true", text);
            Assert.Contains("\"DebugRecordigns\": true", text); // the typo is still there to fix
            Assert.Contains("\"Future\"", text);
            Assert.DoesNotContain("\"debugrecordings\"", text); // read as DebugRecordings, not kept twice
        }
        finally { Directory.Delete(Path.GetDirectoryName(path)!, recursive: true); }
    }

    [Fact]
    public void An_invalid_file_is_copied_before_it_is_overwritten()
    {
        var path = TempPath();
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            const string broken = """{ "Hotkey": "F13" "Sounds": false }""";
            File.WriteAllText(path, broken);
            Assert.Null(SettingsStore.TryLoad(path));
            Assert.Equal(broken, File.ReadAllText(path)); // TryLoad doesn't rewrite
            SettingsStore.Save(path, new DictationSettings());
            Assert.Equal(broken, File.ReadAllText(SettingsStore.InvalidCopyPath(path)));
            Assert.NotNull(SettingsStore.TryLoad(path));
        }
        finally { Directory.Delete(Path.GetDirectoryName(path)!, recursive: true); }
    }

    [Fact]
    public void Creates_defaults_and_round_trips()
    {
        var path = Path.Combine(Path.GetTempPath(), "yapomatic-test-" + Guid.NewGuid(), "config.json");
        try
        {
            var created = SettingsStore.LoadOrCreate(path);
            Assert.True(File.Exists(path));
            Assert.Equal("Ctrl+Shift+D", created.Hotkey);

            created.Hotkey = "F13";
            created.ExtraVocabulary.Add("Bonesaw");
            SettingsStore.Save(path, created);

            var loaded = SettingsStore.LoadOrCreate(path);
            Assert.Equal("F13", loaded.Hotkey);
            Assert.Equal(["Bonesaw"], loaded.ExtraVocabulary);
            Assert.Equal(created.HallucinationBlocklist, loaded.HallucinationBlocklist);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(path)!, recursive: true);
        }
    }

    [Fact]
    public void Tolerates_comments_and_missing_fields()
    {
        var path = Path.Combine(Path.GetTempPath(), "yapomatic-test-" + Guid.NewGuid() + ".json");
        try
        {
            File.WriteAllText(path, "{ // my hotkey\n \"Hotkey\": \"Alt+F1\", }");
            var s = SettingsStore.LoadOrCreate(path);
            Assert.Equal("Alt+F1", s.Hotkey);
            Assert.Equal(1500, s.SilenceTimeoutMs);
            Assert.Contains("\"DiscordKey\"", File.ReadAllText(path)); // missing fields written back
        }
        finally
        {
            File.Delete(path);
        }
    }
}
