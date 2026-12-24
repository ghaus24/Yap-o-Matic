using Whisper.net;
using Whisper.net.LibraryLoader;

namespace YapOMatic.Core;

/// <param name="UseGpu">Try CUDA first. False is for tools and tests: the app only runs Whisper on a graphics card.</param>
/// <param name="BeamSize">0 = greedy (one reading); 5 or 8 keeps that many while decoding.</param>
/// <param name="GpuOnly">Fail to load rather than run on the processor.</param>
/// <param name="Runtimes">The native libraries to try, in order, instead of what UseGpu picks: for the dev
/// developer tools, whose builds carry the extra ones such as Vulkan.</param>
public sealed record TranscriberOptions(
    string ModelPath,
    bool UseGpu,
    string Language,
    IReadOnlyList<string> ExtraVocabulary,
    int BeamSize = 0,
    bool GpuOnly = false,
    IReadOnlyList<RuntimeLibrary>? Runtimes = null);

/// <summary>Whisper couldn't start on the NVIDIA graphics card (an old card, a broken driver, missing CUDA files).</summary>
public sealed class GpuUnavailableException()
    : Exception("Whisper couldn't start on the NVIDIA graphics card.");

/// <summary>Whisper.net wrapper: loads once, keeps the model resident, transcribes 16 kHz mono clips.</summary>
public sealed class Transcriber : ISpeechEngine
{
    /// <summary>Short WoW vocabulary hint; Whisper's prompt is limited (~224 tokens), so keep it lean.</summary>
    public const string BaseVocabulary =
        "World of Warcraft chat. LFM, LF1M, LFG, DPS, tank, heals, WTS, WTB, brb, afk, gg, ty, omw, " +
        "Stormwind, Orgrimmar, Ironforge, Undercity, Thunder Bluff, Darnassus, " +
        "Molten Core, Onyxia, Blackwing Lair, Blackrock Depths, Stratholme, Scholomance, Zul'Gurub.";

    // shortcut: a fixed cap keeps the prompt inside Whisper's ~224-token limit with the base list;
    // names past it are not hinted (the addon still matches them).
    public const int MaxExtraWords = 25;

    /// <summary>One loaded model and the gate its users take turns through; unloaded when the last one is disposed.</summary>
    sealed class Model(WhisperFactory factory)
    {
        public readonly WhisperFactory Factory = factory;
        public readonly SemaphoreSlim Gate = new(1, 1);
        public int Users;
    }

    readonly Model _model;
    string _language;
    readonly int _beamSize;
    readonly int _audioContext;
    WhisperProcessor _processor;
    IReadOnlyList<string> _extra;
    readonly SemaphoreSlim _gate;
    bool _disposed;

    public string Name => SpeechEngines.WhisperName(_beamSize);
    public string Backend { get; }
    public string ModelPath { get; }

    Transcriber(Model model, string language, IReadOnlyList<string> extra, string backend, string modelPath, int beamSize, int audioContext = 0)
    {
        _model = model;
        _gate = model.Gate;
        _language = language;
        _beamSize = beamSize;
        _audioContext = audioContext;
        _extra = extra;
        _processor = Build(extra, audioContext);
        Interlocked.Increment(ref model.Users);
        Backend = backend;
        ModelPath = modelPath;
    }

    /// <summary>
    /// The same loaded model decoding with another beam size (0 = greedy): no second load, no second copy
    /// in memory. The two never run at once, and the model stays loaded until both are disposed.
    /// </summary>
    public Transcriber WithBeam(int beamSize)
    {
        _gate.Wait();
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return new(_model, _language, _extra, Backend, ModelPath, beamSize, _audioContext);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Encoder frames per message for <see cref="WithAudioContext"/>: <see cref="FitClip"/> sizes it to each clip.</summary>
    public const int FullContext = 0, FitClip = -1;

    /// <summary>
    /// The same loaded model with a shorter audio window, for the developer tool. Whisper always encodes 30 s
    /// (1500 frames, 20 ms each) however short the clip; this encodes only <paramref name="frames"/>, which
    /// is faster and can be less accurate. Audio past the window is not heard. <see cref="FitClip"/> builds
    /// a decoder per message, just big enough for that clip.
    /// </summary>
    public Transcriber WithAudioContext(int frames)
    {
        _gate.Wait();
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return new(_model, _language, _extra, Backend, ModelPath, _beamSize, frames);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Frames for a clip under <see cref="FitClip"/>: its length, plus 1 s of room, at most the full 1500.</summary>
    public static int FitFrames(int samples) => Math.Min(1500, (samples + SileroVad.SampleRate / 50 - 1) / (SileroVad.SampleRate / 50) + 50);

    public static string Prompt(IEnumerable<string> extra)
    {
        var words = extra.Where(w => !string.IsNullOrWhiteSpace(w)).Distinct(StringComparer.OrdinalIgnoreCase).Take(MaxExtraWords).ToList();
        return words.Count == 0 ? BaseVocabulary : BaseVocabulary + " " + string.Join(", ", words) + ".";
    }

    WhisperProcessor Build(IEnumerable<string> extra, int audioContext = 0)
    {
        var b = _model.Factory.CreateBuilder()
            .WithLanguage(_language)
            .WithPrompt(Prompt(extra))
            .WithNoSpeechThreshold(0.6f)
            .WithProbabilities(); // each piece's probability, for HeardWord
        // A beam can recover a word a greedy first pick got wrong ("suck you buzz" for "succubus").
        if (_beamSize > 1) b.WithBeamSearchSamplingStrategy(s => s.WithBeamSize(_beamSize));
        if (audioContext > 0) b.WithAudioContextSize(audioContext);
        return b.Build();
    }

    /// <summary>The speech language Whisper is told ("en"), as in <see cref="DictationSettings.Language"/>.</summary>
    public string Language => _language;

    /// <summary>Changes the speech language without reloading the model; waits for any running transcription.</summary>
    public async Task SetLanguageAsync(string language)
    {
        await _gate.WaitAsync();
        try
        {
            if (_disposed || language == _language) return;
            var old = _processor;
            _language = language;
            _processor = Build(_extra, _audioContext);
            old.Dispose();
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Swaps the spelling hints (e.g. player names); waits for any running transcription.</summary>
    public async Task SetVocabularyAsync(IReadOnlyList<string> extra)
    {
        await _gate.WaitAsync();
        try
        {
            if (_disposed) return; // switched away from while a name refresh was on its way
            var old = _processor;
            _processor = Build(extra, _audioContext);
            _extra = extra;
            old.Dispose();
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Loads the model and runs a warm-up pass. Slow: call off the UI thread. With
    /// <see cref="TranscriberOptions.GpuOnly"/> it throws <see cref="GpuUnavailableException"/> when CUDA
    /// can't be used (about 2 s in), instead of running on the processor (~12 s per message with the large model).
    /// </summary>
    public static Transcriber Load(TranscriberOptions o)
    {
        // Never Cuda alone: when its DLLs can't load, Whisper.net 1.9.1 then aborts the whole process
        // (GGML_ASSERT in ggml.cpp) instead of throwing. With Cpu after it, it lands there and says so.
        RuntimeOptions.RuntimeLibraryOrder = o.Runtimes is { } order ? [.. order]
            : o.UseGpu || o.GpuOnly
            ? [RuntimeLibrary.Cuda, RuntimeLibrary.Cpu]
            : [RuntimeLibrary.Cpu];

        var factory = WhisperFactory.FromPath(o.ModelPath);
        var backend = RuntimeOptions.LoadedLibrary?.ToString() ?? "Unknown";
        // Checked before the warm-up, which is the slow part on a processor (12 s). The library is picked
        // once per process, so a later try in the same run ends here too.
        if (o.GpuOnly && RuntimeOptions.LoadedLibrary != RuntimeLibrary.Cuda)
        {
            factory.Dispose();
            throw new GpuUnavailableException();
        }

        var t = new Transcriber(new Model(factory), o.Language, o.ExtraVocabulary, backend, o.ModelPath, o.BeamSize);
        t.WarmUp();
        return t;
    }

    void WarmUp()
    {
        // First inference pays CUDA init (~1.4 s on a 5090); do it now, not on the first dictation.
        var silence = new float[SileroVad.SampleRate];
        _processor.Process(silence);
    }

    public async Task<IReadOnlyList<string>> TranscribeAsync(float[] samples, CancellationToken ct = default) =>
        (await TranscribeWordsAsync(samples, ct)).Segments;

    public async Task<(IReadOnlyList<string> Segments, IReadOnlyList<HeardWord>? Words)> TranscribeWordsAsync(float[] samples, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var segments = new List<string>();
            var pieces = new List<IEnumerable<(string, float)>>();
            using var fit = _audioContext == FitClip ? Build(_extra, FitFrames(samples.Length)) : null;
            await foreach (var seg in (fit ?? _processor).ProcessAsync(samples, ct))
            {
                segments.Add(seg.Text);
                pieces.Add((seg.Tokens ?? []).Select(t => (t.Text ?? "", t.Probability)));
            }
            return (segments, Words(pieces));
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Whisper's pieces grouped into the words of its text: a piece that starts with a space starts a
    /// word, and so does each segment. Special pieces ("[_BEG_]", "[_TT_150]", "&lt;|endoftext|&gt;") are
    /// left out. A word's confidence is its least likely piece with a letter or digit, so a comma Whisper
    /// was unsure of doesn't make "Mogor," look misheard; a word of punctuation alone takes its own.
    /// </summary>
    public static List<HeardWord> Words(IEnumerable<IEnumerable<(string Text, float P)>> segments)
    {
        var words = new List<HeardWord>();
        foreach (var seg in segments)
        {
            var text = new System.Text.StringBuilder();
            float? letters = null, any = null;
            void Flush()
            {
                var w = text.ToString().Trim();
                if (w.Length > 0) words.Add(new(w, MathF.Round((letters ?? any ?? 0) * 1000) / 1000));
                (text.Length, letters, any) = (0, null, null);
            }
            foreach (var (piece, p) in seg)
            {
                if (IsSpecial(piece)) continue;
                if (piece.StartsWith(' ')) Flush();
                text.Append(piece);
                any = Math.Min(any ?? 1, p);
                if (piece.Any(char.IsLetterOrDigit)) letters = Math.Min(letters ?? 1, p);
            }
            Flush();
        }
        return words;
    }

    static bool IsSpecial(string piece) =>
        (piece.StartsWith("[_") && piece.EndsWith(']')) || (piece.StartsWith("<|") && piece.EndsWith("|>"));

    public void Dispose()
    {
        // Waits for a running transcription, so an engine can be dropped while the app is in use.
        _gate.Wait();
        try
        {
            if (_disposed) return;
            _disposed = true;
            _processor.Dispose();
            if (Interlocked.Decrement(ref _model.Users) == 0) _model.Factory.Dispose();
        }
        finally
        {
            _gate.Release();
        }
    }
}
