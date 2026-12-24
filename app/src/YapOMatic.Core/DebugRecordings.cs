using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace YapOMatic.Core;

/// <summary>One debug recording: &lt;stamp&gt;.json next to &lt;stamp&gt;.wav.</summary>
public sealed class DebugRecord
{
    public DateTime At { get; set; }            // UTC, when the clip was transcribed
    public string Engine { get; set; } = "";
    public string Model { get; set; } = "";
    public string Backend { get; set; } = "";
    public List<string> Hints { get; set; } = []; // exactly what the engine was given
    public string Heard { get; set; } = "";     // the engine's raw output
    public string Text { get; set; } = "";      // after the hallucination filter
    /// <summary>Heard's words with the engine's confidence in each (Whisper, from 0.29.1); absent for Parakeet and older recordings.</summary>
    public List<HeardWord>? Words { get; set; }
    /// <summary>Text with the term matcher's fixes written in (FixGameTerms), when it changed anything.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Matched { get; set; }
    public string? Typed { get; set; }          // what went to WoW, if anything
    public bool Ok { get; set; }
    public string Result { get; set; } = "";
    public string Trigger { get; set; } = "";   // hotkey, or how the endpoint detector stopped
    public int SpeechMs { get; set; }
    public int ClipMs { get; set; }
    public long TranscribeMs { get; set; }
    public DebugLabel? Label { get; set; }
    /// <summary>The other engines on the same clip, after the message was sent (DebugShadowEngine).</summary>
    public List<DebugShadow>? Shadows { get; set; }

    /// <summary>Recordings before 0.12.0 had one other engine; read into <see cref="Shadows"/>, never written.</summary>
    public DebugShadow? Shadow { get => null; set { if (value is not null) (Shadows ??= []).Add(value); } }

    /// <summary>The .json's path; not saved.</summary>
    [JsonIgnore] public string Path { get; set; } = "";
    [JsonIgnore] public string WavPath => System.IO.Path.ChangeExtension(Path, ".wav");
}

/// <summary>Another engine's transcript of a recording's clip, with the hints it took.</summary>
public sealed class DebugShadow
{
    public string Engine { get; set; } = "";
    public string Model { get; set; } = "";
    public string Backend { get; set; } = "";
    public string Heard { get; set; } = "";
    public string Text { get; set; } = "";
    /// <summary>As <see cref="DebugRecord.Words"/>.</summary>
    public List<HeardWord>? Words { get; set; }
    public long TranscribeMs { get; set; }
}

/// <summary>What the addon's debug log says became of a recording, and the right answer when it knows one.</summary>
public sealed class DebugLabel
{
    /// <summary>What was actually said, or null when only the addon's outcome is known.</summary>
    public string? Truth { get; set; }
    /// <summary>"fix" (/yom fix), "confirm" (sent unchanged), "confirm-edited" (rebuilt around the edit), "review" (set in the developer tool).</summary>
    public string? Source { get; set; }
    public string? Target { get; set; }
    public string? Sent { get; set; }
    public string? Name { get; set; }
    public string? AddonResult { get; set; }
    public string? Channel { get; set; }
    public string? WhisperWord { get; set; }
    public List<AddonNames.Candidate>? Candidates { get; set; }
    public string? Ties { get; set; }
    public string? Fixes { get; set; }
    public string? Known { get; set; }
    /// <summary>The player's target when it was a player.</summary>
    public string? TargetName { get; set; }
    /// <summary>
    /// Whom a whisper was meant for (a whisper test, /yom debug test): the right answer for the name only, with
    /// no <see cref="Truth"/> for the rest, so it counts toward whisper-name results and not word errors.
    /// </summary>
    public string? Meant { get; set; }
    /// <summary>During a whisper test, every name the whisper was matched against, for replaying the matching.</summary>
    public List<AddonNames.KnownName>? Names { get; set; }
    /// <summary>
    /// True when the developer tool marked the clip as nothing to score (a cough, someone else talking, cut
    /// off): it has no right answer and never gets one from the addon's log. Absent otherwise.
    /// </summary>
    public bool? Unusable { get; set; }
}

/// <summary>
/// The debug recordings folder: every dictation's clip and what happened to it, labelled from the
/// addon's debug log. Only written when DebugRecordings is on, and never deleted by the app.
/// </summary>
public static partial class DebugRecordings
{
    public static string DefaultFolder => System.IO.Path.Combine(Downloads.Root, "debug", "recordings");

    static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>Writes &lt;folder&gt;\yyyy-MM-dd\HHmmss-fff.wav and .json (local time in the names).</summary>
    public static string Save(string folder, float[] clip, DebugRecord record)
    {
        var local = record.At.ToLocalTime();
        var dir = Directory.CreateDirectory(System.IO.Path.Combine(folder, local.ToString("yyyy-MM-dd"))).FullName;
        record.Path = System.IO.Path.Combine(dir, local.ToString("HHmmss-fff") + ".json");
        WriteWav(record.WavPath, clip);
        Write(record);
        return record.Path;
    }

    static void Write(DebugRecord r) => File.WriteAllText(r.Path, JsonSerializer.Serialize(r, Json));

    /// <summary>All recordings, newest first. Unreadable ones are skipped.</summary>
    public static List<DebugRecord> Load(string folder)
    {
        if (!Directory.Exists(folder)) return [];
        var list = new List<DebugRecord>();
        foreach (var f in Directory.EnumerateFiles(folder, "*.json", SearchOption.AllDirectories))
        {
            try
            {
                if (JsonSerializer.Deserialize<DebugRecord>(File.ReadAllText(f), Json) is not { } r) continue;
                r.Path = f;
                if (File.Exists(r.WavPath)) list.Add(r);
            }
            catch (Exception ex) when (ex is IOException or JsonException) { }
        }
        return list.OrderByDescending(r => r.At).ToList();
    }

    /// <summary>The developer tool's label source: a right answer a person set, which nothing replaces.</summary>
    public const string Review = "review";

    /// <summary>
    /// Sets a recording's right answer by hand (the developer tool) and saves it; blank takes it away. The
    /// rest of the label, what the addon made of the dictation, stays. The tool's undo passes the source
    /// the answer had before, so putting back an addon's answer doesn't turn it into a reviewed one.
    /// </summary>
    public static void SetTruth(DebugRecord r, string? truth, string source = Review)
    {
        r.Label ??= new DebugLabel();
        (r.Label.Truth, r.Label.Source) = string.IsNullOrWhiteSpace(truth) ? (null, null) : (truth.Trim(), source);
        if (r.Label.Truth is not null) r.Label.Unusable = null; // an answer says it's usable after all
        Write(r);
    }

    /// <summary>
    /// Marks a recording as nothing to score (the developer tool), which takes its right answer away, or
    /// takes the mark off again. Saved at once.
    /// </summary>
    public static void SetUnusable(DebugRecord r, bool unusable)
    {
        r.Label ??= new DebugLabel();
        if (unusable) (r.Label.Truth, r.Label.Source, r.Label.Unusable) = (null, null, true);
        else r.Label.Unusable = null;
        Write(r);
    }

    /// <summary>
    /// Labels recordings from the addon's debug log: an entry belongs to the recording whose typed text it
    /// received, within two minutes. Returns how many recordings changed.
    /// </summary>
    public static int ApplyAddonLog(string folder, IEnumerable<AddonNames.DebugLogEntry> entries)
    {
        var records = Load(folder).Where(r => r.Typed is not null).ToList();
        var changed = 0;
        foreach (var e in entries)
        {
            var at = DateTimeOffset.FromUnixTimeSeconds(e.At).UtcDateTime;
            var key = Normalize(e.Heard);
            var r = records.Where(r => Normalize(r.Typed!) == key && Math.Abs((r.At - at).TotalSeconds) < 120)
                .MinBy(r => Math.Abs((r.At - at).TotalSeconds));
            if (r is null) continue;
            var label = Label(e);
            // The log is read again at every /reload: an answer set in the developer tool outlasts it.
            if (r.Label is { Source: Review } reviewed) (label.Truth, label.Source) = (reviewed.Truth, reviewed.Source);
            // So does a clip marked unusable there: the log's answer for it is not wanted.
            if (r.Label is { Unusable: true }) (label.Truth, label.Source, label.Unusable) = (null, null, true);
            if (r.Label is not null && JsonSerializer.Serialize(r.Label, Json) == JsonSerializer.Serialize(label, Json)) continue;
            r.Label = label;
            Write(r);
            changed++;
        }
        return changed;
    }

    /// <summary>
    /// The right answer an entry gives: a /yom fix as typed; a confirm-mode send unchanged means it heard
    /// right; an edited one is the edit with the channel words (and any "send it") put back around it.
    /// </summary>
    public static DebugLabel Label(AddonNames.DebugLogEntry e)
    {
        var label = new DebugLabel
        {
            Target = e.Target, Sent = e.Sent, Name = e.Name, AddonResult = e.Result, Channel = e.Channel,
            WhisperWord = e.WhisperWord, Candidates = e.Candidates is { Count: > 0 } c ? [.. c] : null,
            Ties = e.Ties, Fixes = e.Fixes, Known = e.Known,
            TargetName = e.TargetName, Meant = e.Meant, Names = e.Names is { Count: > 0 } n ? [.. n] : null,
        };
        if (!string.IsNullOrWhiteSpace(e.Fix)) (label.Truth, label.Source) = (e.Fix.Trim(), "fix");
        else if (e.Mode == "confirm" && e.Sent is not null && e.Sent == e.Shown) (label.Truth, label.Source) = (e.Heard, "confirm");
        else if (e.Mode == "confirm" && e.Sent is not null)
            (label.Truth, label.Source) = (string.Join(' ', new[] { e.Prefix, e.Sent, e.Suffix }.Where(s => !string.IsNullOrEmpty(s))), "confirm-edited");
        return label;
    }

    /// <summary>
    /// Why a whisper went where it did, for a recording with a right answer: the name meant (the first word
    /// after "whisper" in a /yom fix, or the target a confirm-mode send accepted) against what the engine
    /// heard and whom the addon picked. Null when it isn't a whisper or nothing says which name was meant.
    /// </summary>
    public static string? WhisperCause(DebugRecord r)
    {
        if (r.Label is not { WhisperWord: { } heardWord } l) return null;
        var picked = l.Target is { } t && t.StartsWith("WHISPER:") ? FirstName(t["WHISPER:".Length..]) : null;
        string? meant = null;
        if (l.Source == "fix" && l.Truth is { } truth)
        {
            // The name sits where the heard whisper word did ("Whisper Gromish, hi" / "Whisper Gromash, hi"),
            // whatever the channel word is.
            var words = truth.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var at = Array.IndexOf((r.Typed ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries), heardWord);
            if (at >= 0 && at < words.Length) meant = Key(words[at]);
        }
        else if (l.Source is "confirm" or "confirm-edited") meant = picked;
        else if (l.Meant is { } m) meant = FirstName(m); // a whisper test: the target
        if (meant is null) return null;

        var heardRight = Key(heardWord) == meant;
        if (picked == meant) return heardRight ? "right" : "misheard, fixed by name matching";
        var rank = l.Candidates?.FindIndex(c => FirstName(c.Name) == meant) ?? -1;
        var how = heardRight ? "heard right" : "misheard";
        if (rank >= 0)
        {
            var c = l.Candidates![rank];
            return $"{how}, but {(l.Ties is null ? "matched someone else" : "tied")}: {c.Name} was candidate #{rank + 1} (distance {c.D}{(c.From is null ? "" : ", " + c.From)})";
        }
        return $"{how}, and the name wasn't among the {l.Candidates?.Count ?? 0} closest known names";
    }

    static string FirstName(string full) => Key(full.Split(' ', '-')[0]);
    static string Key(string s) => new([.. s.ToLowerInvariant().Where(char.IsLetter)]);

    static string Normalize(string s) => NonWord().Replace(s.ToLowerInvariant(), " ").Trim();

    [GeneratedRegex(@"[^\p{L}\p{N}']+")]
    private static partial Regex NonWord();

    /// <summary>16 kHz mono 16-bit PCM.</summary>
    public static void WriteWav(string path, float[] samples)
    {
        using var w = new BinaryWriter(File.Create(path));
        var bytes = samples.Length * 2;
        w.Write("RIFF"u8); w.Write(36 + bytes); w.Write("WAVE"u8);
        w.Write("fmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1);
        w.Write(SileroVad.SampleRate); w.Write(SileroVad.SampleRate * 2); w.Write((short)2); w.Write((short)16);
        w.Write("data"u8); w.Write(bytes);
        foreach (var s in samples) w.Write((short)Math.Clamp(s * 32767f, short.MinValue, short.MaxValue));
    }

    /// <summary>Samples of a 16-bit PCM wav (16 kHz mono, as <see cref="WriteWav"/> writes them).</summary>
    public static float[] ReadWav(string path)
    {
        using var br = new BinaryReader(File.OpenRead(path));
        br.ReadBytes(12);
        while (true)
        {
            var id = new string(br.ReadChars(4));
            var size = br.ReadInt32();
            if (id != "data") { br.BaseStream.Seek(size, SeekOrigin.Current); continue; }
            var samples = new float[size / 2];
            for (var i = 0; i < samples.Length; i++) samples[i] = br.ReadInt16() / 32768f;
            return samples;
        }
    }
}
