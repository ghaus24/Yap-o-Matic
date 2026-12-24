using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using SherpaOnnx;

namespace YapOMatic.Core;

/// <summary>
/// How Parakeet decodes; the defaults are what the app runs, and the developer tool's variants change
/// them. 1 s of silence after the clip since 0.29.0, which also went greedy because sherpa-onnx's beam
/// search dropped speech. From 0.42.0 it's beam search again, on sherpa-onnx 2.0.3 where that is fixed,
/// with the length reward: 123 of 168 labelled recordings right in chat against greedy's 119, the
/// difference being messages greedy cut off after a pause.
/// </summary>
/// <param name="TailPadMs">Silence added after the clip.</param>
/// <param name="LeadPadMs">Silence added before the clip.</param>
/// <param name="Method">sherpa's decoding: modified_beam_search (the only one with hotwords) or greedy_search.</param>
/// <param name="Paths">Readings kept by modified_beam_search.</param>
/// <param name="Places">Hint the places in <see cref="ParakeetTranscriber.BaseHotwords"/>, not only the channel words.</param>
/// <param name="BlankPenalty">Subtracted from "no word here" at each step: higher writes more words.</param>
/// <param name="Gain">Scale the clip so its loudest sample is this (0 = as recorded).</param>
/// <param name="Reward">
/// modified_beam_search only, sherpa-onnx 2.0.2 and later: added to a reading's score for every word
/// piece, so one that stops after a pause no longer beats the whole sentence (0 = none; their fix for
/// beam search dropping speech on these models recommends 0.5).
/// </param>
public sealed record ParakeetTuning(
    int TailPadMs = 1000,
    int LeadPadMs = 0,
    string Method = "modified_beam_search",
    int Paths = 4,
    bool Places = true,
    float BlankPenalty = 0,
    float Gain = 0,
    float Reward = 0.5f)
{
    /// <summary>"tail=500,paths=8,method=greedy_search": any of the parameters, by short name.</summary>
    public static ParakeetTuning Parse(string text)
    {
        var t = new ParakeetTuning();
        foreach (var part in text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var (key, value) = (part.Split('=')[0], part.Split('=').ElementAtOrDefault(1) ?? "");
            var f = () => float.Parse(value, CultureInfo.InvariantCulture);
            t = key switch
            {
                "tail" => t with { TailPadMs = int.Parse(value) },
                "lead" => t with { LeadPadMs = int.Parse(value) },
                "method" => t with { Method = value },
                "paths" => t with { Paths = int.Parse(value) },
                "places" => t with { Places = value is "1" or "true" },
                "blank" => t with { BlankPenalty = f() },
                "gain" => t with { Gain = f() },
                "reward" => t with { Reward = f() },
                _ => throw new FormatException($"Unknown Parakeet setting \"{key}\" (tail, lead, method, paths, places, blank, gain, reward)"),
            };
        }
        return t;
    }
}

/// <summary>
/// NVIDIA Parakeet TDT 0.6B v3 (int8) through sherpa-onnx, on the CPU. Spelling hints are hotwords:
/// sherpa boosts their word pieces while decoding, given fresh with each dictation's stream. Only beam
/// search uses them, which is what the app runs (<see cref="ParakeetTuning"/>); they bring few names
/// (1-2 game terms of 25), so names still reach chat mostly through the addon's matching.
/// </summary>
public sealed class ParakeetTranscriber : ISpeechEngine
{
    /// <summary>Subfolder of the models folder holding <see cref="Files"/>.</summary>
    public const string Folder = "parakeet-tdt-0.6b-v3-int8";
    public static readonly string[] Files = ["encoder.int8.onnx", "decoder.int8.onnx", "joiner.int8.onnx", "tokens.txt"];

    /// <summary>
    /// Hotword boost. Of 1.5/2/2.5/3 on the name clips, 2.5 got the most names with the fewest other
    /// words broken (3 turned "dropped the staff" into "Drakth").
    /// </summary>
    public const float DefaultBoost = 2.5f;

    /// <summary>
    /// Always hinted, ahead of the names: the addon's channel words (a misheard "Wisper" would go to the
    /// default channel) and the places Whisper's prompt names.
    /// </summary>
    public static readonly string[] BaseHotwords =
    [
        "Whisper", "Guild", "Officer", "Party", "Raid", "Say", "Yell", "Reply", "Trade", "General", "Emote",
        "Stormwind", "Orgrimmar", "Ironforge", "Undercity", "Thunder Bluff", "Darnassus",
        "Molten Core", "Onyxia", "Blackwing Lair", "Blackrock Depths", "Stratholme", "Scholomance", "Zul'Gurub",
    ];
    /// <summary>How many of <see cref="BaseHotwords"/> are channel words; the rest are places.</summary>
    public const int ChannelWords = 11;

    // shortcut: a fixed cap for now; each hotword is another chance to pull a word toward a name.
    public const int MaxHotwords = 100;

    readonly IntPtr _recognizer;
    readonly SemaphoreSlim _gate = new(1, 1);
    readonly float _boost;
    readonly ParakeetTuning _tuning;
    string _hotwords = "";
    bool _disposed;

    public string Name => SpeechEngines.Parakeet;
    public string Backend => "Cpu";
    public string ModelPath { get; }

    ParakeetTranscriber(IntPtr recognizer, string modelPath, float boost, ParakeetTuning tuning)
    {
        _recognizer = recognizer;
        ModelPath = modelPath;
        _boost = boost;
        _tuning = tuning;
    }

    /// <summary>The folder holding all of <see cref="Files"/>, or null when they aren't all downloaded.</summary>
    public static string? FindDirectory(string? modelsDirectory)
    {
        var root = ModelLocator.FindModelsDirectory(modelsDirectory, Path.Combine(Folder, Files[0]));
        if (root is null) return null;
        var dir = Path.Combine(root, Folder);
        return Files.All(f => File.Exists(Path.Combine(dir, f))) ? dir : null;
    }

    /// <summary>Loads the model and runs a warm-up pass. Slow (~2 s): call off the UI thread.</summary>
    public static ParakeetTranscriber Load(string directory, IReadOnlyList<string> words, float boost = DefaultBoost, ParakeetTuning? tuning = null)
    {
        tuning ??= new();
        // sherpa's hotword encoder wants a vocab file with scores; Parakeet ships only tokens.txt.
        var vocab = Path.Combine(directory, "bpe.vocab");
        var tokens = Path.Combine(directory, "tokens.txt");
        if (!File.Exists(vocab) || File.GetLastWriteTimeUtc(vocab) < File.GetLastWriteTimeUtc(tokens))
            File.WriteAllLines(vocab, VocabLines(File.ReadLines(tokens)));

        var c = new OfflineRecognizerConfig();
        // The app's files are the int8 export; a folder with the full-precision one (encoder.onnx ...,
        // for the developer tool's) is taken as it is.
        string Model(int i) => File.Exists(Path.Combine(directory, Files[i])) ? Path.Combine(directory, Files[i]) : Path.Combine(directory, Files[i].Replace(".int8", ""));
        c.ModelConfig.Transducer.Encoder = Model(0);
        c.ModelConfig.Transducer.Decoder = Model(1);
        c.ModelConfig.Transducer.Joiner = Model(2);
        c.ModelConfig.Tokens = tokens;
        c.ModelConfig.ModelType = "nemo_transducer";
        c.ModelConfig.NumThreads = Math.Clamp(Environment.ProcessorCount / 2, 1, 8);
        c.ModelConfig.ModelingUnit = "bpe";
        c.ModelConfig.BpeVocab = vocab;
        c.DecodingMethod = tuning.Method; // modified_beam_search is the only one that applies hotwords
        c.MaxActivePaths = tuning.Paths;
        c.HotwordsScore = boost;
        c.BlankPenalty = tuning.BlankPenalty;
        var handle = Native.SherpaOnnxCreateOfflineRecognizer(ref c);
        if (handle == IntPtr.Zero) throw new InvalidOperationException($"Couldn't load the Parakeet model from {directory}.");

        var t = new ParakeetTranscriber(handle, Model(0), boost, tuning) { _hotwords = Hotwords(words, boost, tuning.Places) };
        t.Decode(new float[SileroVad.SampleRate]); // the first pass is slower; pay it now
        return t;
    }

    /// <summary>
    /// tokens.txt ("piece id") as sherpa's vocab ("piece score"), special tokens dropped. Scoring by -id
    /// splits names the way Parakeet writes them (short, common pieces) more often than -log(id) or -1 did.
    /// </summary>
    public static IEnumerable<string> VocabLines(IEnumerable<string> tokenLines) =>
        tokenLines.Select(l => l.Split(' '))
            .Where(p => p.Length == 2 && !p[0].StartsWith('<') && int.TryParse(p[1], out _))
            .Select(p => $"{p[0]} -{p[1]}");

    /// <summary>
    /// sherpa's per-stream hotword text: <see cref="BaseHotwords"/>, then up to <see cref="MaxHotwords"/>
    /// of <paramref name="words"/>, as "Name :3/Other Name :3". Characters that mean something to it
    /// ('/', ':', '#', '@' at a word start) are dropped, like everything but letters, digits, ' and -.
    /// </summary>
    public static string Hotwords(IEnumerable<string> words, float boost = DefaultBoost, bool places = true)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var lines = new List<string>();
        var score = " :" + boost.ToString(CultureInfo.InvariantCulture);
        foreach (var w in places ? BaseHotwords : BaseHotwords[..ChannelWords]) if (seen.Add(w)) lines.Add(w + score);
        var added = 0;
        foreach (var w in words)
        {
            var clean = string.Join(' ', new string((w ?? "").Select(ch => char.IsLetterOrDigit(ch) || ch is '\'' or '-' ? ch : ' ').ToArray())
                .Split(' ', StringSplitOptions.RemoveEmptyEntries));
            if (clean.Length == 0 || !seen.Add(clean)) continue;
            lines.Add(clean + score);
            if (++added == MaxHotwords) break;
        }
        return string.Join('/', lines);
    }

    public async Task SetVocabularyAsync(IReadOnlyList<string> words)
    {
        var text = Hotwords(words, _boost, _tuning.Places);
        await _gate.WaitAsync();
        try { _hotwords = text; }
        finally { _gate.Release(); }
    }

    public async Task<IReadOnlyList<string>> TranscribeAsync(float[] samples, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            // Not cancellable once decoding starts; it takes ~0.1 s for a chat line.
            var text = await Task.Run(() => Decode(samples), ct);
            return string.IsNullOrWhiteSpace(text) ? [] : [text.Trim()];
        }
        finally
        {
            _gate.Release();
        }
    }

    string Decode(float[] samples)
    {
        // Never empty: the base hotwords are always there. Only beam search takes them: a greedy
        // recognizer given hotwords crashed the process (sherpa-onnx 2.0.1).
        var p = _tuning.Method == "modified_beam_search"
            ? Native.SherpaOnnxCreateOfflineStreamWithHotwords(_recognizer, Encoding.UTF8.GetBytes(_hotwords + "\0"))
            : Native.SherpaOnnxCreateOfflineStream(_recognizer);
        using var stream = new OfflineStream(p);
        if (_tuning.Reward != 0 && _tuning.Method == "modified_beam_search")
            Native.SherpaOnnxOfflineStreamSetOption(p, "length_reward"u8.ToArray().Append((byte)0).ToArray(), Encoding.UTF8.GetBytes(_tuning.Reward.ToString(CultureInfo.InvariantCulture) + "\0"));
        stream.AcceptWaveform(SileroVad.SampleRate, Prepare(samples));
        Native.SherpaOnnxDecodeOfflineStream(_recognizer, p);
        return stream.Result.Text;
    }

    float[] Prepare(float[] samples)
    {
        var (lead, tail) = (_tuning.LeadPadMs * SileroVad.SampleRate / 1000, _tuning.TailPadMs * SileroVad.SampleRate / 1000);
        var peak = _tuning.Gain > 0 ? samples.Select(MathF.Abs).DefaultIfEmpty(0).Max() : 0;
        var scale = peak > 0 ? _tuning.Gain / peak : 1;
        if (lead == 0 && tail == 0 && scale == 1) return samples;
        var output = new float[lead + samples.Length + tail];
        for (var i = 0; i < samples.Length; i++) output[lead + i] = samples[i] * scale;
        return output;
    }

    public void Dispose()
    {
        // Waits for a running transcription, so an engine can be dropped while the app is in use.
        _gate.Wait();
        try
        {
            if (_disposed) return;
            _disposed = true;
            Native.SherpaOnnxDestroyOfflineRecognizer(_recognizer);
        }
        finally
        {
            _gate.Release();
        }
    }

    // The C# wrapper hides the recognizer handle and has no per-stream hotwords, so these are called directly.
    static class Native
    {
        const string Dll = "sherpa-onnx-c-api";
        [DllImport(Dll)] public static extern IntPtr SherpaOnnxCreateOfflineRecognizer(ref OfflineRecognizerConfig config);
        [DllImport(Dll)] public static extern void SherpaOnnxDestroyOfflineRecognizer(IntPtr recognizer);
        [DllImport(Dll)] public static extern IntPtr SherpaOnnxCreateOfflineStreamWithHotwords(IntPtr recognizer, byte[] hotwordsUtf8);
        [DllImport(Dll)] public static extern IntPtr SherpaOnnxCreateOfflineStream(IntPtr recognizer);
        [DllImport(Dll)] public static extern void SherpaOnnxOfflineStreamSetOption(IntPtr stream, byte[] keyUtf8, byte[] valueUtf8);
        [DllImport(Dll)] public static extern void SherpaOnnxDecodeOfflineStream(IntPtr recognizer, IntPtr stream);
    }
}
