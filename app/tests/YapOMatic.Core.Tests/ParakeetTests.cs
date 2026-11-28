using YapOMatic.Core;

namespace YapOMatic.Core.Tests;

public class ParakeetTests
{
    static string[] Names(string hotwords) =>
        hotwords.Split('/').Skip(ParakeetTranscriber.BaseHotwords.Length).ToArray();

    [Fact]
    public void Hotwords_are_boosted_and_separated_by_slashes()
    {
        Assert.Equal(["Thrall :2.5", "Girthquake Tremor :2.5"], Names(ParakeetTranscriber.Hotwords(["Thrall", "Girthquake Tremor"])));
        Assert.Equal(["Thrall :4"], Names(ParakeetTranscriber.Hotwords(["Thrall"], 4f)));
    }

    [Fact]
    public void Channel_words_are_always_hinted_first()
    {
        var all = ParakeetTranscriber.Hotwords([]).Split('/');
        Assert.Equal("Whisper :2.5", all[0]);
        Assert.Contains("Guild :2.5", all);
        Assert.Equal(ParakeetTranscriber.BaseHotwords.Length, all.Length);
    }

    [Fact]
    public void Hotwords_drop_characters_sherpa_reads_as_syntax_and_duplicates()
    {
        // '/' separates hotwords, ':' starts a score, '#' a threshold, '@' a phrase.
        var names = Names(ParakeetTranscriber.Hotwords(["a/b", ":3", "#x @y", "Kael'thas", "kael'thas", "  ", "Drek-Thar!", "guild"]));
        Assert.Equal(["a b :2.5", "3 :2.5", "x y :2.5", "Kael'thas :2.5", "Drek-Thar :2.5"], names);
    }

    [Fact]
    public void Names_stop_at_the_cap()
    {
        var names = Names(ParakeetTranscriber.Hotwords(Enumerable.Range(1, 150).Select(i => "Name" + i)));
        Assert.Equal(ParakeetTranscriber.MaxHotwords, names.Length);
        Assert.Equal("Name100 :2.5", names[^1]);
    }

    [Fact]
    public void Vocab_scores_pieces_by_minus_id_and_skips_special_tokens()
    {
        var lines = ParakeetTranscriber.VocabLines(["<unk> 0", "<|pnc|> 5", "▁the 260", "ing 300", "bad line"]);
        Assert.Equal(["▁the -260", "ing -300"], lines);
    }

    [Fact]
    public void Download_items_land_in_the_folder_the_engine_looks_in()
    {
        Assert.All(Downloads.Parakeet, i => Assert.Equal(Path.Combine("models", ParakeetTranscriber.Folder), i.TargetFolder));
        Assert.Equal(ParakeetTranscriber.Files.Order(), Downloads.Parakeet.SelectMany(i => i.Files).Order());
        Assert.All(Downloads.Parakeet, i => Assert.Matches("^[0-9a-f]{64}$", i.Sha256));
    }

    [Theory]
    // Without an NVIDIA graphics card it's Parakeet, whatever the settings say or have downloaded.
    [InlineData("Whisper", false, true, "Parakeet")]
    [InlineData("Whisper beam 5", false, false, "Parakeet")]
    [InlineData("Parakeet", false, false, "Parakeet")]
    [InlineData(null, false, true, "Parakeet")]
    // With one: the pick, and Whisper until Parakeet is downloaded. Every Whisper is beam 5 since 0.24.0.
    [InlineData("Whisper beam 5", true, true, "Whisper beam 5")]
    [InlineData("Whisper", true, true, "Whisper beam 5")]
    [InlineData("Whisper beam 8", true, false, "Whisper beam 5")]
    [InlineData("Parakeet", true, true, "Parakeet")]
    [InlineData("Parakeet", true, false, "Whisper beam 5")]
    [InlineData("Wisper", true, true, "Whisper beam 5")]
    [InlineData(null, true, true, "Whisper beam 5")]
    public void The_engine_that_runs_depends_on_the_graphics_card(string? setting, bool nvidiaGpu, bool parakeetDownloaded, string runs) =>
        Assert.Equal(runs, SpeechEngines.Resolve(setting, nvidiaGpu, parakeetDownloaded));

    [Fact]
    public void Engine_defaults_to_Whisper_only_with_an_NVIDIA_GPU()
    {
        Assert.Equal(SpeechEngines.WhisperBeam5, DictationSettings.DefaultEngine(nvidiaGpu: true));
        Assert.Equal(SpeechEngines.WhisperBeam5, SpeechEngines.Choice("Whisper beam 8"));
        Assert.Equal(SpeechEngines.Parakeet, SpeechEngines.Choice("PARAKEET"));
        Assert.Equal(SpeechEngines.Parakeet, DictationSettings.DefaultEngine(nvidiaGpu: false));
        Assert.Equal(DictationSettings.DefaultEngine(Downloads.HasNvidiaDriver()), new DictationSettings().Engine);
        Assert.True(SpeechEngines.IsParakeet("parakeet"));
        Assert.False(SpeechEngines.IsParakeet("Whisper"));
    }

    [Theory]
    [InlineData("Whisper", 0)]
    [InlineData("Whisper beam 5", 5)]
    [InlineData("whisper BEAM 8", 8)]
    [InlineData("Whisper beam 1", 0)]
    [InlineData("Whisper beam lots", 0)]
    [InlineData("Parakeet", 0)]
    [InlineData(null, 0)]
    public void Whisper_beam_size_comes_from_the_engine_name(string? engine, int beam)
    {
        Assert.Equal(beam, SpeechEngines.WhisperBeamSize(engine));
        if (beam > 0) Assert.Equal(beam, SpeechEngines.WhisperBeamSize(SpeechEngines.WhisperName(beam)));
        Assert.Equal(SpeechEngines.Whisper, SpeechEngines.WhisperName(0));
        Assert.Equal(SpeechEngines.WhisperBeam5, SpeechEngines.WhisperName(5));
    }
}

public class ParakeetModelTests
{
    const string Encoder = ParakeetTranscriber.Folder + "/encoder.int8.onnx";

    static ParakeetTranscriber Load(params string[] words) => Load(null, words);

    static ParakeetTranscriber Load(ParakeetTuning? tuning, params string[] words) =>
        ParakeetTranscriber.Load(ParakeetTranscriber.FindDirectory(TestFiles.ModelsDirectory(Encoder))!, words, tuning: tuning);

    [RequiresModelFact(Encoder)]
    public async Task Transcribes_test_clip()
    {
        using var t = Load();
        var text = string.Join(" ", await t.TranscribeAsync(DebugRecordings.ReadWav(TestFiles.Wav("guild.wav"))));
        // Greedy, as the app runs it, writes "molten core": the capitals came from the hotwords.
        Assert.Contains("Molten Core", text, StringComparison.OrdinalIgnoreCase);
    }

    [RequiresModelFact(Encoder)]
    public async Task Hotword_fixes_a_name_it_otherwise_mishears()
    {
        // Without the hint it writes "Zavius". Only beam search applies hotwords; the app decodes greedily.
        var clip = DebugRecordings.ReadWav(TestFiles.Wav("xavius.wav"));
        using var t = Load(new ParakeetTuning(Method: "modified_beam_search"), "Xavius");
        Assert.Contains("Xavius", string.Join(" ", await t.TranscribeAsync(clip)));
        await t.SetVocabularyAsync([]);
        Assert.DoesNotContain("Xavius", string.Join(" ", await t.TranscribeAsync(clip)));
    }

    [RequiresModelFact(Encoder)]
    public async Task Runs_alongside_Silero_on_one_onnx_runtime()
    {
        // sherpa-onnx brings its own onnxruntime.dll; only the app's newer one is shipped.
        using var t = Load();
        using var vad = new SileroVad(TestFiles.Model("silero_vad.onnx")!);
        Assert.True(vad.Process(new float[SileroVad.FrameSamples]) < 0.5f);
        Assert.NotNull(await t.TranscribeAsync(new float[SileroVad.SampleRate]));
    }
}
