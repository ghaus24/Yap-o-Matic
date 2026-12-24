using System.Diagnostics;
using YapOMatic.Core;

namespace YapOMatic;

public enum DictationState { Loading, Idle, Listening, Transcribing, Error }

/// <summary>How a dictation ended, for the tray's Recent list. Text is what the speech engine heard, if anything.</summary>
public sealed record DictationOutcome(DateTime At, string? Text, bool Ok, string Result);

/// <summary>
/// The dictation state machine: Idle → Listening → Transcribing → Idle.
/// Public methods and events run on the UI thread; audio frames arrive on the capture thread.
/// </summary>
sealed class DictationController : IDisposable
{
    DictationSettings _settings;
    WowDelivery _delivery;
    readonly DiscordMute _discord;
    ISpeechEngine _transcriber;
    IReadOnlyList<ISpeechEngine> _shadows; // debug recordings: the other engines, run after each send
    readonly SileroVad _vad;
    readonly MicRecorder _mic = new();
    readonly Beeper _beeper;
    readonly SynchronizationContext _ui;

    readonly object _audioLock = new();
    readonly List<float> _samples = [];
    EndpointDetector? _detector;
    bool _capturing;
    CancellationTokenSource? _transcribeCts;
    readonly Stopwatch _sinceStop = new();
    readonly Stopwatch _listening = new();

    public DictationState State { get; private set; } = DictationState.Idle;
    public event Action<DictationState>? StateChanged;
    public event Action<string>? Transcribed;
    public event Action<string>? Notice;
    /// <summary>The text after it was typed into WoW.</summary>
    public event Action<string>? Sent;
    /// <summary>Every dictation's end, except setup-guide test runs.</summary>
    public event Action<DictationOutcome>? Finished;
    /// <summary>Mic loudness (RMS, 0..1) of each frame while listening.</summary>
    public event Action<float>? Level;
    /// <summary>Test run for the setup guide: transcribes as usual but types nothing into WoW.</summary>
    public bool Rehearsal { get; set; }
    // Rehearsal as it was when this dictation started: the guide can change pages while it's transcribing.
    bool _rehearsing;

    public DictationController(DictationSettings settings, WowDelivery delivery, DiscordMute discord,
        ISpeechEngine transcriber, SileroVad vad, Beeper beeper, SynchronizationContext ui, IReadOnlyList<ISpeechEngine>? shadows = null)
    {
        _shadows = shadows ?? [];
        _settings = settings;
        _delivery = delivery;
        _discord = discord;
        _transcriber = transcriber;
        _vad = vad;
        _beeper = beeper;
        _ui = ui;
        _mic.Frame += OnFrame;
        _mic.Failed += ex => _ui.Post(_ => FailCapture(ex), null);
        WatchSavedFiles();
        LoadTermsIfOn();
    }

    /// <summary>Applies reloaded settings; takes effect from the next dictation.</summary>
    public void Reconfigure(DictationSettings settings, WowDelivery delivery)
    {
        _settings = settings;
        _delivery = delivery;
        WatchSavedFiles();
        LoadTermsIfOn();
    }

    // Fix game names (beta): the term matcher and the addon's Parse.lua, which says where the message
    // starts (the channel word and a whisper's name are never fixed). Loaded once, the first time it's on.
    Task<(TermMatcher Matcher, AddonLua Addon)?>? _terms;

    void LoadTermsIfOn()
    {
        if (!_settings.FixGameTerms || _terms is not null) return;
        _terms = Task.Run<(TermMatcher, AddonLua)?>(() =>
        {
            try
            {
                var sw = Stopwatch.StartNew();
                var matcher = TermMatcher.LoadForChat(TermMatcher.ShippedFolder);
                var addon = new AddonLua(Path.Combine(AppContext.BaseDirectory, "addon", "YapOMatic", "Parse.lua"));
                Log.Info($"Fix game names: term matcher loaded in {sw.ElapsedMilliseconds} ms");
                return (matcher, addon);
            }
            catch (Exception ex)
            {
                Log.Error("Fix game names: couldn't load the term matcher", ex);
                return null;
            }
        });
    }

    /// <summary>The text with misheard game names fixed, when that's on and the player speaks English.</summary>
    async Task<string> FixGameTermsAsync(string text)
    {
        if (!_settings.FixGameTerms || !_settings.Language.StartsWith("en", StringComparison.OrdinalIgnoreCase)) return text;
        LoadTermsIfOn();
        if (await _terms! is not { } terms) return text;
        var hints = _hints;
        try
        {
            var sw = Stopwatch.StartNew();
            // One dictation at a time, so the addon's Lua (not thread-safe) is never run twice at once.
            var proposals = await Task.Run(() => terms.Matcher.ChatProposals(text, hints, terms.Addon.PrefixWords(text)));
            if (proposals.Count == 0) return text;
            var fixedText = TermMatcher.Apply(text, proposals);
            Log.Info($"Fix game names ({sw.ElapsedMilliseconds} ms): " +
                     string.Join("; ", proposals.Select(p => $"\"{p.Heard}\" to \"{p.Written}\" ({p.Kind}, {p.Distance:0.##} away)")));
            return fixedText;
        }
        catch (Exception ex)
        {
            Log.Error("Fix game names failed; sending the text as heard", ex);
            return text;
        }
    }

    TaskCompletionSource? _idle;

    /// <summary>
    /// Switches the speech engine (and the debug background ones) between dictations: a running dictation
    /// finishes on the engine it started with. The caller disposes whatever is no longer used, afterwards.
    /// </summary>
    public async Task SetEnginesAsync(ISpeechEngine transcriber, IReadOnlyList<ISpeechEngine> shadows)
    {
        // A newly loaded engine has only the settings' own words; give it what the others have.
        var hints = _hints;
        await Task.Run(() => transcriber.SetVocabularyAsync(hints));
        while (State is DictationState.Listening or DictationState.Transcribing)
            await (_idle ??= new(TaskCreationOptions.RunContinuationsAsynchronously)).Task;
        _transcriber = transcriber;
        _shadows = shadows;
        _namesSignature = null; // the next dictation's refresh gives every engine the names as they are then
    }

    FileSystemWatcher? _savedWatcher;
    System.Threading.Timer? _savedTimer;

    /// <summary>
    /// Debug recordings: labels them when WoW saves the addon's files (/reload, logout), not at the next
    /// dictation, which may never come in that session.
    /// </summary>
    void WatchSavedFiles()
    {
        _savedWatcher?.Dispose();
        _savedWatcher = null;
        if (!_settings.DebugRecordings || _delivery.Install?.FlavorDirectory is not { } flavor) return;
        var accounts = Path.Combine(flavor, "WTF", "Account");
        if (!Directory.Exists(accounts)) return;
        // Mid-dictation it's left to the next dictation's own refresh.
        _savedTimer ??= new(o => _ui.Post(s => { if (State == DictationState.Idle) _ = RefreshNamesAsync(); }, null));
        var w = new FileSystemWatcher(accounts, "YapOMatic.lua") { IncludeSubdirectories = true };
        // WoW writes the account's and the character's file in a row, each replaced by a rename: read once they've settled.
        void Saved(object s, FileSystemEventArgs e) => _savedTimer.Change(2000, Timeout.Infinite);
        w.Changed += Saved;
        w.Created += Saved;
        w.Renamed += (s, e) => Saved(s, e);
        w.EnableRaisingEvents = true;
        _savedWatcher = w;
    }

    string? _namesSignature;
    IReadOnlyList<string>? _vocabularyFor; // settings list the current hints were built from
    IReadOnlyList<string> _hints = [];     // what the engine has now, for debug recordings
    DictationOutcome? _outcome;            // the current dictation's, for debug recordings

    /// <summary>
    /// Gives the speech engine the addon's player names and nicknames as spelling hints, re-reading
    /// WoW's saved file only when it changed (or the settings' own list did).
    /// </summary>
    async Task RefreshNamesAsync()
    {
        try
        {
            var settings = _settings;
            var flavor = _delivery.Install?.FlavorDirectory;
            if (flavor is null) return;
            var signature = await Task.Run(() => AddonNames.Signature(flavor));
            if (signature == _namesSignature && ReferenceEquals(_vocabularyFor, settings.ExtraVocabulary)) return;
            var names = await Task.Run(() => AddonNames.Read(flavor));
            var known = await Task.Run(() => AddonNames.ReadKnown(flavor));
            // The user's lists first, then friends; the engine keeps as many as it takes (Whisper 25,
            // Parakeet 100). The guild roster waits for the narrowed whisper pass.
            IReadOnlyList<string> hints = [.. settings.ExtraVocabulary, .. names, .. known.Friends];
            var (main, shadows) = (_transcriber, _shadows);
            await Task.Run(() => main.SetVocabularyAsync(hints));
            foreach (var shadow in shadows) await Task.Run(() => shadow.SetVocabularyAsync(hints));
            _hints = hints;
            // The engine was switched meanwhile: leave the signature, so the next refresh reaches the new one.
            if (ReferenceEquals(main, _transcriber))
            {
                _namesSignature = signature;
                _vocabularyFor = settings.ExtraVocabulary;
            }
            Log.Info($"{main.Name} hints: {names.Count} names and words from the addon lists" +
                     (names.Count > 0 ? ": " + string.Join(", ", names) : "") +
                     $"; {known.Friends.Count} friends and {known.Guild.Count} guild names saved at last logout");
            if (settings.DebugRecordings)
            {
                var labelled = await Task.Run(() => DebugRecordings.ApplyAddonLog(DebugRecordings.DefaultFolder, AddonNames.ReadDebugLog(flavor)));
                if (labelled > 0) Log.Info($"Debug: labelled {labelled} recordings from the addon's debug log");
            }
        }
        catch (Exception ex)
        {
            Log.Error("Couldn't read the addon's player names", ex);
        }
    }

    /// <summary>Main hotkey: start listening, or stop early if already listening.</summary>
    public void OnHotkey()
    {
        switch (State)
        {
            case DictationState.Idle: StartListening(); break;
            case DictationState.Listening: Finish(manual: true, EndpointResult.Continue); break;
            // Transcribing: ignore; it takes well under a second.
        }
    }

    public void OnCancel()
    {
        if (State == DictationState.Listening)
        {
            StopCapture();
            _beeper.Play(Cue.Error);
            Notice?.Invoke("Dictation cancelled.");
            Done(null, false, "cancelled");
            SetState(DictationState.Idle);
        }
        else if (State == DictationState.Transcribing)
        {
            _transcribeCts?.Cancel();
        }
    }

    void StartListening()
    {
        _rehearsing = Rehearsal;
        lock (_audioLock)
        {
            _samples.Clear();
            _vad.Reset();
            _detector = new EndpointDetector(new EndpointOptions(
                FrameMs: SileroVad.FrameSamples * 1000 / SileroVad.SampleRate,
                SpeechThreshold: _settings.VadThreshold,
                SilenceTimeoutMs: _settings.SilenceTimeoutMs,
                MinSpeechMs: _settings.MinSpeechMs,
                NoSpeechTimeoutMs: _settings.NoSpeechTimeoutMs,
                MaxRecordingMs: _settings.MaxRecordingMs));
            _capturing = true;
        }

        try
        {
            _mic.Start(MicRecorder.FindDevice(_settings.Microphone));
        }
        catch (Exception ex)
        {
            FailCapture(ex);
            return;
        }

        _listening.Restart();
        _ = RefreshNamesAsync(); // while the user talks, so the hints are usually fresh by the time it transcribes
        try
        {
            _discord.Begin();
        }
        catch (Exception ex)
        {
            Log.Error("Could not press Discord key", ex); // dictation still works, just unmuted
        }
        _beeper.Play(Cue.Start);
        SetState(DictationState.Listening);
        Log.Info("Listening");
    }

    void OnFrame(float[] frame)
    {
        EndpointResult result;
        lock (_audioLock)
        {
            if (!_capturing || _detector is null) return;
            _samples.AddRange(frame);
            result = _detector.Push(_vad.Process(frame));
            if (Level is not null)
            {
                var sum = 0f;
                foreach (var s in frame) sum += s * s;
                var rms = MathF.Sqrt(sum / frame.Length);
                _ui.Post(_ => Level?.Invoke(rms), null);
            }
            if (result == EndpointResult.Continue) return;
            _capturing = false; // ignore any frames after the decision
        }
        _ui.Post(_ => Finish(manual: false, result), null);
    }

    async void Finish(bool manual, EndpointResult result)
    {
        if (State != DictationState.Listening) return;

        float[] clip;
        int speechMs, audioMs, samples;
        bool enough;
        lock (_audioLock)
        {
            _capturing = false;
            var d = _detector!;
            speechMs = d.SpeechMs;
            audioMs = d.ElapsedMs;
            samples = _samples.Count;
            enough = d.HasEnoughSpeech;
            clip = SpeechClip.Extract(_samples, d.FirstSpeechFrame, d.LastSpeechFrame,
                SileroVad.FrameSamples, SileroVad.SampleRate);
        }
        StopCapture();
        _sinceStop.Restart();

        var why = manual ? "hotkey" : result.ToString();
        Log.Info($"Stopped ({why}): audio {audioMs} ms ({samples} samples), wall {_listening.ElapsedMilliseconds} ms, speech {speechMs} ms");
        if (!enough)
        {
            Log.Info("No speech");
            _beeper.Play(Cue.Error);
            Notice?.Invoke("Didn't hear anything.");
            Done(null, false, "didn't hear anything");
            SetState(DictationState.Idle);
            return;
        }

        _beeper.Play(Cue.Stop);
        SetState(DictationState.Transcribing);
        _transcribeCts = new CancellationTokenSource();
        _outcome = null;
        string? heard = null;
        var rec = _settings.DebugRecordings && !_rehearsing ? new DebugRecord
        {
            Engine = _transcriber.Name, Model = Path.GetFileName(_transcriber.ModelPath), Backend = _transcriber.Backend,
            Trigger = why, SpeechMs = speechMs, ClipMs = clip.Length * 1000 / SileroVad.SampleRate,
        } : null;
        try
        {
            var sw = Stopwatch.StartNew();
            var (segments, words) = await Task.Run(() => _transcriber.TranscribeOrCancelAsync(clip, _transcribeCts.Token));
            var text = TranscriptFilter.Clean(segments, _settings.HallucinationBlocklist);
            if (rec is not null)
            {
                // Read after the engine ran, so a name refresh started with the dictation has usually landed.
                (rec.At, rec.TranscribeMs, rec.Heard, rec.Text, rec.Hints) = (DateTime.UtcNow, sw.ElapsedMilliseconds, string.Concat(segments).Trim(), text, [.. _hints]);
                rec.Words = words is null ? null : [.. words];
            }
            Log.Info($"Transcribed ({why}, speech {speechMs} ms, clip {clip.Length * 1000 / SileroVad.SampleRate} ms, " +
                     $"{_transcriber.Name.ToLowerInvariant()} {sw.ElapsedMilliseconds} ms, end-to-stop {_sinceStop.ElapsedMilliseconds} ms): \"{text}\"");

            if (text.Length > 0)
            {
                var heardText = text;
                text = await FixGameTermsAsync(text);
                if (rec is not null && text != heardText) rec.Matched = text;
            }

            if (text.Length == 0)
            {
                _beeper.Play(Cue.Error);
                Notice?.Invoke("Couldn't make out any words.");
                var raw = string.Concat(segments).Trim(); // what the hallucination filter threw away
                Done(raw.Length > 0 ? raw : null, false, raw.Length > 0 ? "blocked" : "no words");
            }
            else if (_rehearsing)
            {
                Transcribed?.Invoke(text);
            }
            else
            {
                heard = text;
                Transcribed?.Invoke(text);
                switch (await _delivery.DeliverAsync(text))
                {
                    case DeliveryResult.Sent:
                        Sent?.Invoke(text);
                        Done(text, true, "typed into WoW");
                        break;
                    case DeliveryResult.NotInFront:
                        _beeper.Play(Cue.Error);
                        Notice?.Invoke("WoW wasn't the active window, so nothing was sent. \"Recent\" in the tray menu has it.");
                        Done(text, false, "WoW wasn't in front");
                        break;
                    case DeliveryResult.NotInstalled:
                        _beeper.Play(Cue.Error);
                        Notice?.Invoke("Couldn't find WoW: Forever. Set WowPath in the settings file.");
                        Done(text, false, "WoW not found");
                        break;
                }
            }
        }
        catch (OperationCanceledException)
        {
            Notice?.Invoke("Dictation cancelled.");
            Done(heard, false, "cancelled");
        }
        catch (Exception ex)
        {
            Log.Error("Transcription or delivery failed", ex);
            _beeper.Play(Cue.Error);
            Notice?.Invoke("Dictation failed: " + ex.Message);
            Done(heard, false, "failed: " + ex.Message);
        }
        finally
        {
            _transcribeCts.Dispose();
            _transcribeCts = null;
            SetState(DictationState.Idle);
            if (rec is not null) SaveRecording(clip, rec, heard);
        }
    }

    /// <summary>Debug recordings: the clip and what became of it, for the developer tool. Never in the way of dictating.</summary>
    void SaveRecording(float[] clip, DebugRecord rec, string? typed)
    {
        if (rec.At == default) rec.At = DateTime.UtcNow; // cancelled before the engine finished
        if (_outcome is { } o) (rec.Ok, rec.Result) = (o.Ok, o.Result);
        rec.Typed = rec.Ok ? typed : null;
        var blocklist = _settings.HallucinationBlocklist;
        var shadows = _shadows; // as they are for this dictation; the engine can be switched before they've run
        _ = Task.Run(async () =>
        {
            try
            {
                // After the send, one at a time, so they never delay a message. shortcut: normal priority; each
                // is ~0.1-0.2 s of CPU (Parakeet) or GPU (Whisper) work per dictation alongside WoW.
                foreach (var shadow in shadows)
                {
                    try
                    {
                        var sw = Stopwatch.StartNew();
                        var (segments, words) = await shadow.TranscribeWordsAsync(clip);
                        (rec.Shadows ??= []).Add(new DebugShadow
                        {
                            Engine = shadow.Name, Model = Path.GetFileName(shadow.ModelPath), Backend = shadow.Backend,
                            Heard = string.Concat(segments).Trim(), Text = TranscriptFilter.Clean(segments, blocklist),
                            Words = words is null ? null : [.. words], TranscribeMs = sw.ElapsedMilliseconds,
                        });
                    }
                    catch (Exception ex) { Log.Error($"Debug: {shadow.Name} (background) failed", ex); }
                }
                var path = DebugRecordings.Save(DebugRecordings.DefaultFolder, clip, rec);
                Log.Info($"Debug: saved {path}" + string.Concat((rec.Shadows ?? []).Select(s => $"; {s.Engine} heard \"{s.Text}\" in {s.TranscribeMs} ms")));
            }
            catch (Exception ex) { Log.Error("Debug: couldn't save the recording", ex); }
        });
    }

    /// <summary>Debug recordings: the newest recording transcribed again with the engine and hints in use now.</summary>
    public async Task<(DebugRecord Then, string Now)?> ReplayLastAsync()
    {
        if (State != DictationState.Idle) return null;
        var last = await Task.Run(() => DebugRecordings.Load(DebugRecordings.DefaultFolder).FirstOrDefault());
        if (last is null) return null;
        await RefreshNamesAsync();
        var clip = await Task.Run(() => DebugRecordings.ReadWav(last.WavPath));
        var sw = Stopwatch.StartNew();
        var now = TranscriptFilter.Clean(await Task.Run(() => _transcriber.TranscribeAsync(clip)), _settings.HallucinationBlocklist);
        Log.Info($"Debug: replayed {last.Path} with {_transcriber.Name} in {sw.ElapsedMilliseconds} ms: \"{now}\" (then {last.Engine}: \"{last.Text}\")");
        return (last, now);
    }

    void StopCapture()
    {
        lock (_audioLock) _capturing = false;
        _mic.Stop();
    }

    void FailCapture(Exception ex)
    {
        Log.Error("Microphone capture failed", ex);
        StopCapture();
        _beeper.Play(Cue.Error);
        Notice?.Invoke("Microphone error: " + ex.Message);
        Done(null, false, "microphone error");
        SetState(DictationState.Idle);
    }

    void Done(string? text, bool ok, string result)
    {
        _outcome = new(DateTime.Now, text, ok, result);
        if (!_rehearsing) Finished?.Invoke(_outcome);
    }

    void SetState(DictationState s)
    {
        // Every way out of a dictation lands here, so this is where Discord gets unmuted.
        if (s is DictationState.Idle or DictationState.Error) _discord.End();
        State = s;
        StateChanged?.Invoke(s);
        if (s is not (DictationState.Listening or DictationState.Transcribing) && _idle is { } idle)
        {
            _idle = null;
            idle.SetResult(); // an engine switch was waiting for the dictation to end
        }
    }

    public void Dispose()
    {
        _transcribeCts?.Cancel();
        _savedWatcher?.Dispose();
        _savedTimer?.Dispose();
        _mic.Dispose();
        _discord.End();
    }
}
