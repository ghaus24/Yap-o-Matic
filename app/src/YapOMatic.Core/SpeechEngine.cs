namespace YapOMatic.Core;

/// <summary>A loaded speech-to-text model. Transcribes 16 kHz mono clips; one at a time.</summary>
public interface ISpeechEngine : IDisposable
{
    /// <summary>"Parakeet" or "Whisper beam 5" (any "Whisper beam N" for the dev tools), as in <see cref="DictationSettings.Engine"/>.</summary>
    string Name { get; }

    /// <summary>Where it runs: "Cuda", "Cpu", …</summary>
    string Backend { get; }

    string ModelPath { get; }

    /// <summary>Swaps the spelling hints (player names, extra words); waits for a running transcription.</summary>
    Task SetVocabularyAsync(IReadOnlyList<string> words);

    Task<IReadOnlyList<string>> TranscribeAsync(float[] samples, CancellationToken ct = default);

    /// <summary>
    /// <see cref="TranscribeAsync"/> plus how sure the engine was of each word, when it says (Whisper);
    /// null words otherwise (Parakeet's C# result has no scores).
    /// </summary>
    async Task<(IReadOnlyList<string> Segments, IReadOnlyList<HeardWord>? Words)> TranscribeWordsAsync(float[] samples, CancellationToken ct = default) =>
        (await TranscribeAsync(samples, ct), null);
}

/// <summary>
/// A word as the engine wrote it, punctuation included ("Mogor,"), and its confidence: the lowest
/// probability among the word's pieces, so one piece guessed at makes the whole word unsure.
/// </summary>
public sealed record HeardWord(string Text, float P);

public static class SpeechEngines
{
    public const string Parakeet = "Parakeet";
    public const string Whisper = "Whisper";

    /// <summary>
    /// The one Whisper choice since 0.24.0. On 103 labelled game recordings greedy Whisper had 8 % word
    /// errors, beam 5 and beam 8 both 4 %; beam 8 took ~20 ms more for one game term.
    /// </summary>
    public const string WhisperBeam5 = "Whisper beam 5";

    public static bool IsParakeet(string? engine) => string.Equals(engine, Parakeet, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// How many readings Whisper keeps while decoding: 0 is its default (greedy, one reading), from
    /// "Whisper beam N". Anything that isn't Parakeet is Whisper, so a mistyped engine gives 0.
    /// </summary>
    public static int WhisperBeamSize(string? engine) =>
        engine is not null && engine.StartsWith(Whisper + " beam ", StringComparison.OrdinalIgnoreCase)
        && int.TryParse(engine[(Whisper + " beam ").Length..], out var n) && n is > 1 and <= 16 ? n : 0;

    /// <summary>
    /// The engine that runs for a setting, by <see cref="ISpeechEngine.Name"/>. Whisper needs an NVIDIA
    /// graphics card (on a processor it takes seconds per message and mishears channel words),
    /// so without one it's always Parakeet. With one, Parakeet runs once it's downloaded. Every Whisper
    /// setting, the old "Whisper" and "Whisper beam 8" included, runs <see cref="WhisperBeam5"/>.
    /// </summary>
    public static string Resolve(string? engine, bool nvidiaGpu, bool parakeetDownloaded) =>
        !nvidiaGpu || (IsParakeet(engine) && parakeetDownloaded) ? Parakeet : WhisperBeam5;

    /// <summary>The choice a setting stands for: Parakeet, else Whisper beam 5 (old Whisper values included).</summary>
    public static string Choice(string? engine) => IsParakeet(engine) ? Parakeet : WhisperBeam5;

    /// <summary>The engine name of Whisper with that beam size.</summary>
    public static string WhisperName(int beamSize) => beamSize > 1 ? $"{Whisper} beam {beamSize}" : Whisper;

    /// <summary>
    /// <see cref="ISpeechEngine.TranscribeWordsAsync"/>, throwing <see cref="OperationCanceledException"/> when
    /// <paramref name="ct"/> was cancelled meanwhile even if the engine finished anyway: Parakeet can't stop
    /// once decoding, and Whisper only checks between pieces. A cancelled dictation must send nothing.
    /// </summary>
    public static async Task<(IReadOnlyList<string> Segments, IReadOnlyList<HeardWord>? Words)> TranscribeOrCancelAsync(
        this ISpeechEngine engine, float[] samples, CancellationToken ct)
    {
        var result = await engine.TranscribeWordsAsync(samples, ct);
        ct.ThrowIfCancellationRequested();
        return result;
    }
}
