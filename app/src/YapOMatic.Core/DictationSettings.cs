using System.Text.Json;
using System.Text.Json.Serialization;

namespace YapOMatic.Core;

/// <summary>User-editable app settings, stored as JSON in %APPDATA%\YapOMatic\config.json.</summary>
public sealed class DictationSettings
{
    /// <summary>Starts dictation; pressing it again while listening stops early.</summary>
    public string Hotkey { get; set; } = "Ctrl+Shift+D";

    /// <summary>Optional key that aborts the current dictation. Null = none.</summary>
    public string? CancelHotkey { get; set; }

    /// <summary>Microphone name (prefix match). Null = Windows default input device.</summary>
    public string? Microphone { get; set; }

    /// <summary>Folder holding model files. Null = the first-run download folder.</summary>
    public string? ModelsDirectory { get; set; }

    /// <summary>
    /// Speech engine: "Whisper beam 5" or "Parakeet" (CPU, hotword name hints). Any other Whisper value
    /// ("Whisper", "Whisper beam 8", from before 0.24.0) runs beam 5. Without an NVIDIA graphics card Parakeet runs whatever this
    /// says; with one, Parakeet is downloaded from Settings and Whisper runs until it is
    /// (<see cref="SpeechEngines.Resolve"/>).
    /// </summary>
    public string Engine { get; set; } = DefaultEngine(Downloads.HasNvidiaDriver());

    /// <summary>
    /// Whisper with an NVIDIA GPU: on real game dictation it was right where Parakeet dropped the words after
    /// a pause. Without one there is only Parakeet.
    /// </summary>
    public static string DefaultEngine(bool nvidiaGpu) => nvidiaGpu ? SpeechEngines.WhisperBeam5 : SpeechEngines.Parakeet;

    /// <summary>Whisper model file; where it's missing, <see cref="Downloads.WhisperFile"/> picks the one that's there.</summary>
    public string Model { get; set; } = "ggml-large-v3-turbo-q8_0.bin";

    public string VadModel { get; set; } = "silero_vad.onnx";

    public string Language { get; set; } = "en";

    /// <summary>Silence after speech that ends the dictation.</summary>
    public int SilenceTimeoutMs { get; set; } = 1500;

    /// <summary>Less detected speech than this is treated as noise and discarded.</summary>
    public int MinSpeechMs { get; set; } = 300;

    /// <summary>Give up if no speech starts within this time after the hotkey.</summary>
    public int NoSpeechTimeoutMs { get; set; } = 5000;

    public int MaxRecordingMs { get; set; } = 30000;

    /// <summary>Silero speech probability needed to count a frame as speech (0..1).</summary>
    public float VadThreshold { get; set; } = 0.5f;

    public bool Sounds { get; set; } = true;

    /// <summary>
    /// Status label over the game: Game (where the addon's confirm box opens, placed in game with /yom move) or
    /// Off. The positions of 0.36 and before (TopCenter ... Custom) count as Game.
    /// </summary>
    public string OverlayPosition { get; set; } = "Game";

    /// <summary>No longer used (since 0.36.7 the label is placed in game): kept so older files still read cleanly.</summary>
    public string? OverlayCustom { get; set; }

    /// <summary>How the status label looks: Modern (a rounded pill with the goblin) or Classic (the flat bar of 0.35).</summary>
    public string OverlayStyle { get; set; } = "Modern";

    /// <summary>WoW install: the "World of Warcraft" folder or its flavor folder. Null = auto-detect.</summary>
    public string? WowPath { get; set; }

    /// <summary>Battle.net product code of WoW: Forever, as found in .build.info / .flavor.info.</summary>
    public string WowProductCode { get; set; } = "wowf";

    /// <summary>"PushToMute" (hold key while dictating) or "Off". "ToggleMute" (before 0.32.0) loads as PushToMute.</summary>
    public string DiscordMode { get; set; } = "PushToMute";

    /// <summary>Key bound to Discord's Push to Mute. F13–F24 don't exist on most keyboards, so they never clash.</summary>
    public string DiscordKey { get; set; } = "F13";

    /// <summary>Extra words to bias recognition toward (names, guild name, slang).</summary>
    public List<string> ExtraVocabulary { get; set; } = [];

    /// <summary>Whole-transcript phrases Whisper is known to invent on silence; dropped.</summary>
    public List<string> HallucinationBlocklist { get; set; } =
    [
        "thanks for watching",
        "thank you for watching",
        "thanks for watching and please subscribe",
        "please subscribe",
        "subtitles by the amara org community",
        "you",
    ];

    /// <summary>
    /// Beta: before typing, fix game names the speech engine misheard ("are you in Mogor" to Mulgore) with
    /// the term matcher (TermMatcher.ForChat). Only when speaking English.
    /// </summary>
    public bool FixGameTerms { get; set; }

    /// <summary>
    /// Checks for new versions, downloads them and installs them while WoW isn't running, all by itself. Off: only
    /// the buttons on the Settings window's Advanced page do.
    /// </summary>
    public bool AutoUpdate { get; set; } = true;

    // Debug recordings: hidden (no Settings control, and left out of the file until set). Add
    // "DebugRecordings": true by hand to save every dictation for the developer tool.
    /// <summary>Saves each dictation's clip and what became of it in the debug recordings folder.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool DebugRecordings { get; set; }

    /// <summary>
    /// Debug recordings: also load every other speech engine choice and run them on each clip after the
    /// message is sent, saving their transcripts with the recording. Read at start-up; costs their memory.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool DebugShadowEngine { get; set; }

    /// <summary>
    /// Names in the file this version doesn't know (a typo, or a setting from a newer version): kept and
    /// written back as they were, so rewriting the file never deletes what someone typed.
    /// </summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Unknown { get; set; }
}

public static class SettingsStore
{
    static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        // Keep "Ctrl+Shift+F12" readable instead of "Ctrl+Shift+F12"; the file is local, not HTML.
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        PropertyNameCaseInsensitive = true, // "debugRecordings" works too; written back as "DebugRecordings"
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    public static string DefaultDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "YapOMatic");

    public static string DefaultPath => Path.Combine(DefaultDirectory, "config.json");

    /// <summary>Loads settings, creating the file with defaults if it doesn't exist.</summary>
    public static DictationSettings LoadOrCreate(string path)
    {
        if (!File.Exists(path))
        {
            var defaults = new DictationSettings();
            Save(path, defaults);
            return defaults;
        }
        var settings = Migrate(JsonSerializer.Deserialize<DictationSettings>(File.ReadAllText(path), Options)
                               ?? new DictationSettings());
        // shortcut: rewriting adds settings introduced since the file was made, but drops // comments.
        Save(path, settings);
        return settings;
    }

    /// <summary>The file's settings without rewriting it, or null when it's missing or not valid JSON.</summary>
    public static DictationSettings? TryLoad(string path)
    {
        try { return File.Exists(path) && JsonSerializer.Deserialize<DictationSettings>(File.ReadAllText(path), Options) is { } s ? Migrate(s) : null; }
        catch (Exception ex) when (ex is JsonException or IOException) { return null; }
    }

    /// <summary>
    /// Settings from before 0.14.0, when Whisper could run on the processor: "UseGpu": false meant "keep
    /// Whisper off the graphics card", which is now picking Parakeet. Both names leave the file, so they
    /// aren't reported as unknown; so do the debug recordings' limits, which went in 0.17.1.
    /// </summary>
    static DictationSettings Migrate(DictationSettings s)
    {
        // Toggle Mute went in 0.32.0: a tap flips the mute, so muting yourself mid-message left you the other way round.
        if (string.Equals(s.DiscordMode, "ToggleMute", StringComparison.OrdinalIgnoreCase)) s.DiscordMode = "PushToMute";
        if (s.Unknown is null) return s;
        string[] retired = ["UseGpu", "CpuFallbackModel", "DebugKeepClips", "DebugKeepDays"];
        foreach (var name in s.Unknown.Keys.ToList())
        {
            var useGpu = name.Equals("UseGpu", StringComparison.OrdinalIgnoreCase);
            if (!retired.Contains(name, StringComparer.OrdinalIgnoreCase)) continue;
            if (useGpu && s.Unknown[name].ValueKind == JsonValueKind.False) s.Engine = SpeechEngines.Parakeet;
            s.Unknown.Remove(name);
        }
        if (s.Unknown.Count == 0) s.Unknown = null;
        return s;
    }

    /// <summary>Where a settings file that wasn't valid JSON is copied before it's overwritten.</summary>
    public static string InvalidCopyPath(string path) => Path.ChangeExtension(path, ".invalid.json");

    public static void Save(string path, DictationSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        // A hand edit with a typo would otherwise be lost to the defaults the app fell back to.
        if (File.Exists(path) && TryLoad(path) is null)
        {
            try { File.Copy(path, InvalidCopyPath(path), overwrite: true); }
            catch (IOException) { }
        }
        File.WriteAllText(path, JsonSerializer.Serialize(settings, Options));
    }
}
