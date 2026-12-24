using System.Diagnostics;
using YapOMatic.Core;

namespace YapOMatic;

/// <summary>Tray icon + menu; owns settings, hotkeys, models and the controller.</summary>
sealed class TrayApp : ApplicationContext, IAppHost
{
    const int MainHotkeyId = 1, CancelHotkeyId = 2;

    /// <summary>"0.4.2", from the project's &lt;Version&gt;.</summary>
    internal static readonly string Version =
        typeof(TrayApp).Assembly.GetName().Version is { } v ? $"{v.Major}.{v.Minor}.{v.Build}" : "?";

    readonly NotifyIcon _tray;
    readonly ToolStripMenuItem _statusItem = new("Starting…") { Enabled = false };
    readonly ToolStripMenuItem _recent = new("Recent") { Enabled = false };
    readonly ToolStripMenuItem _debugMenu = new("Debug") { Visible = false };
    readonly Dictionary<DictationState, Icon> _icons;
    readonly HotkeyWindow _hotkeys = new();
    readonly Beeper _beeper = new();
    readonly DiscordMute _discord = new();
    readonly Overlay _overlay = new() { FontFile = Path.Combine(BundledAddon, "Fonts", "NotoSans-Regular.ttf") };
    readonly SynchronizationContext _ui;
    DictationSettings _settings;
    DictationController? _controller;
    ISpeechEngine? _transcriber;
    readonly List<ISpeechEngine> _shadows = []; // debug recordings: the other engine choices
    SileroVad? _vad;
    string _hotkeyDisplay = "";

    // IGuideHost
    public DictationController? Controller => _controller;
    public string? Backend => _transcriber?.Backend;
    public string? StartupError { get; private set; }
    public event Action? ModelReady;
    public void PauseHotkeys() => _hotkeys.UnregisterAll();
    public void Apply() => ApplySettings();

    // IAppHost
    public DictationState State => _state;
    public string StatusLine => _statusItem.Text ?? "";
    public IReadOnlyList<DictationOutcome> Recent => _recentOutcomes;
    public event Action? StatusChanged;
    readonly List<DictationOutcome> _recentOutcomes = [];
    public UpdateStatus Update => _updater.Status;
    public event Action? UpdateChanged { add => _updater.Changed += value; remove => _updater.Changed -= value; }
    public void CheckForUpdate() => _ = _updater.CheckAsync();

    public void OpenGuide()
    {
        _settingsForm?.Close();
        ShowGuide();
    }

    public TrayApp(bool firstRun = false)
    {
        _ui = SynchronizationContext.Current ?? throw new InvalidOperationException("Program must install the UI SynchronizationContext.");
        _icons = new()
        {
            [DictationState.Loading] = AppIcons.Tray("gray"),
            [DictationState.Idle] = AppIcons.Tray("green"),
            // Transcribing has no colour of its own: it stays red until the message is done.
            [DictationState.Listening] = AppIcons.Tray("red"),
            [DictationState.Transcribing] = AppIcons.Tray("red"),
            [DictationState.Error] = AppIcons.Tray("orange"),
        };

        var menu = new ContextMenuStrip();
        menu.Items.Add(_statusItem);
        menu.Items.Add(_recent);
        menu.Items.Add(new ToolStripSeparator());
        // Bold: what double-clicking the tray icon does.
        var settingsItem = menu.Items.Add("Open Yap-o-Matic", null, (_, _) => ShowSettings());
        settingsItem.Font = new Font(settingsItem.Font, FontStyle.Bold);
        menu.Items.Add("Setup guide…", null, (_, _) => ShowGuide());
        menu.Items.Add("Move the status label…", null, (_, _) => Balloon("Move the status label",
            "In WoW, type /yom move and drag the box where you want it, then click Done and reload. The label goes there too.", ToolTipIcon.Info));
        menu.Items.Add("Open log", null, (_, _) => Open(Log.PathName));
        _debugMenu.DropDownItems.Add("Replay last dictation", null, async (_, _) => await ReplayLast());
        _debugMenu.DropDownItems.Add("Open recordings folder", null, (_, _) =>
        {
            Directory.CreateDirectory(DebugRecordings.DefaultFolder);
            Process.Start(new ProcessStartInfo(DebugRecordings.DefaultFolder) { UseShellExecute = true });
        });
        menu.Items.Add(_debugMenu);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => ExitThread());
        // WinForms puts the menu's bottom at the pointer, which is inside the taskbar; when the taskbar
        // stays on top, the last items are hidden under it. Windows' own menus sit fully above it.
        menu.Opened += (_, _) => KeepInWorkingArea(menu);

        _tray = new NotifyIcon { ContextMenuStrip = menu, Visible = true };
        _tray.MouseDoubleClick += (_, e) => { if (e.Button == MouseButtons.Left) ShowSettings(); };
        _settings = LoadSettings();
        SetState(DictationState.Loading, AsleepText);

        _confirmKeys = new ConfirmKeys(WowInFront);
        _hotkeys.Pressed += id =>
        {
            // A confirm box waiting in WoW: the talk key answers it (once sends, twice drops), the cancel key drops it.
            var answers = _confirmKeys.Pending && _controller?.State == DictationState.Idle;
            if (id == MainHotkeyId) { if (answers) _confirmKeys.Talk(); else _controller?.OnHotkey(); }
            else if (id == CancelHotkeyId) { if (answers) _confirmKeys.Drop(); else _controller?.OnCancel(); }
        };

        WatchSettingsFile();
        _wakeTimer.Tick += (_, _) => CheckAwake();
        _wakeTimer.Start();
        if (!_settings.AutoUpdate) _updater.FindDownloaded(); // Settings offers to install it
        _updateTimer.Tick += (_, _) => { if (_settings.AutoUpdate) CheckForUpdate(); };
        _updateTimer.Start();
        _ = CheckForUpdateSoon();
        if (firstRun) ShowGuide();
        else if (Updater.RestartedInto is { } version)
            Balloon("Yap-o-Matic updated", $"Now version {version}.", ToolTipIcon.Info);
        CheckAwake();
    }

    // ---- updates (installed while asleep, see CheckAwake)

    readonly Updater _updater = new();
    readonly System.Windows.Forms.Timer _updateTimer = new() { Interval = (int)TimeSpan.FromHours(4).TotalMilliseconds };

    async Task CheckForUpdateSoon()
    {
        await Task.Delay(TimeSpan.FromMinutes(1)); // not while the app and the game are starting
        if (_settings.AutoUpdate) CheckForUpdate();
    }

    void ApplyUpdate()
    {
        _wakeTimer.Stop();
        _tray.Visible = false; // the process exits without disposing; no dead icon left in the tray
        _updater.ApplyAndRestart();
    }

    /// <summary>
    /// The Settings window's Install button. Works while WoW runs, unlike updates that install by themselves: the
    /// player picked the moment. False during a dictation, which the restart would lose. The window is open, so the
    /// engine is loaded: the app exits the normal way first, which frees it.
    /// </summary>
    public bool InstallUpdate()
    {
        if (!_updater.Ready || _state is DictationState.Listening or DictationState.Transcribing) return false;
        _settingsForm?.Close(); // saves a change it hasn't yet
        _updater.ApplyAfterExit();
        ExitThread();
        return true;
    }

    // ---- asleep while WoW isn't running

    const string AsleepText = "Asleep — wakes up when WoW starts";
    static readonly TimeSpan SleepAfter = TimeSpan.FromMinutes(1); // a game restart doesn't reload the engine
    readonly System.Windows.Forms.Timer _wakeTimer = new() { Interval = 2000 };
    bool _busy; // loading or unloading the engine
    DateTime? _idleSince;
    (bool Looked, WowInstall? Install) _wow; // looked up once per settings change: the search reads the disk

    /// <summary>
    /// Awake (speech engine loaded, hotkeys on) while WoW: Forever runs, while the settings window or guide
    /// is open (they show and test it), and always when the game isn't found (messages then go to the clipboard).
    /// </summary>
    bool WantAwake() => _settingsForm is { IsDisposed: false } || _guide is { IsDisposed: false } || WowRunning() != false;

    /// <summary>Null when the game isn't found. Compares full paths: Retail and Classic also run a "Wow.exe".</summary>
    bool? WowRunning()
    {
        if (!_wow.Looked) _wow = (true, new WowDelivery(_settings).Install);
        if (_wow.Install is not { } install) return null;
        var running = false;
        foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(install.ExePath)))
            using (p) running |= string.Equals(NativeInput.ProcessPath((uint)p.Id), install.ExePath, StringComparison.OrdinalIgnoreCase);
        return running;
    }

    /// <summary>Every 2 s: loads the engine when it's wanted, unloads it once it hasn't been for <see cref="SleepAfter"/>.</summary>
    void CheckAwake()
    {
        if (_busy || StartupError != null) return; // a failed load isn't retried until the next start, as before
        if (WantAwake())
        {
            _idleSince = null;
            if (_controller is null) _ = LoadModelsAsync();
            return;
        }
        if (_controller is null)
        {
            if (_updater.Ready && _settings.AutoUpdate) ApplyUpdate(); // asleep: WoW isn't running and no window is open
            return;
        }
        if (_switching || _state is DictationState.Listening or DictationState.Transcribing) return;
        _idleSince ??= DateTime.UtcNow;
        if (DateTime.UtcNow - _idleSince >= SleepAfter) _ = SleepAsync();
    }

    /// <summary>Unloads the speech engines and turns the hotkeys off, until <see cref="CheckAwake"/> wakes it.</summary>
    async Task SleepAsync()
    {
        _busy = true;
        try
        {
            var engines = _shadows.Prepend(_transcriber!).ToList();
            var vad = _vad;
            _hotkeys.UnregisterAll();
            _controller!.Dispose();
            (_controller, _transcriber, _vad, _idleSince) = (null, null, null, null);
            _shadows.Clear();
            await Task.Run(() =>
            {
                foreach (var e in engines) e.Dispose();
                vad?.Dispose();
            });
            SetState(DictationState.Loading, AsleepText);
            Log.Info("WoW: Forever closed; unloaded the speech engine until it starts again");
        }
        catch (Exception ex) { Log.Error("Couldn't unload the speech engine", ex); }
        finally { _busy = false; }
    }

    FileSystemWatcher? _watcher;
    readonly System.Windows.Forms.Timer _reloadTimer = new() { Interval = 500 };
    DateTime _appliedWriteTime;

    /// <summary>Hand edits to the settings file apply by themselves, half a second after the last save.</summary>
    void WatchSettingsFile()
    {
        var path = SettingsStore.DefaultPath;
        _reloadTimer.Tick += (_, _) =>
        {
            _reloadTimer.Stop();
            // The windows apply their own saves; skipping here also keeps the guide's paused hotkeys paused.
            if (_settingsForm is { IsDisposed: false } || _guide is { IsDisposed: false }) return;
            if (File.GetLastWriteTimeUtc(path) == _appliedWriteTime) return; // our own save, already applied
            Log.Info("Settings file changed; applying it");
            ApplySettings();
        };
        try
        {
            _watcher = new FileSystemWatcher(Path.GetDirectoryName(path)!, Path.GetFileName(path))
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
            };
            // Editors save by writing, or by writing a temp file and renaming it over the original.
            FileSystemEventHandler changed = (_, _) => _ui.Post(_ => { _reloadTimer.Stop(); _reloadTimer.Start(); }, null);
            _watcher.Changed += changed;
            _watcher.Created += changed;
            _watcher.Renamed += (s, e) => changed(s, e);
            _watcher.EnableRaisingEvents = true;
        }
        catch (Exception ex) { Log.Error("Can't watch the settings file; restart Yap-o-Matic after editing it", ex); }
    }

    static DictationSettings LoadSettings()
    {
        try
        {
            return SettingsStore.LoadOrCreate(SettingsStore.DefaultPath);
        }
        catch (Exception ex)
        {
            Log.Error("Settings file is invalid; using defaults", ex);
            MessageBox.Show($"The settings file has a mistake, so Yap-o-Matic is using defaults for now:\n{ex.Message}\n\n" +
                            "Fix it and save; it applies by itself. If settings are saved before then, your version is kept as " +
                            $"{Path.GetFileName(SettingsStore.InvalidCopyPath(SettingsStore.DefaultPath))}.", "Yap-o-Matic");
            return new DictationSettings();
        }
    }

    string Find(string file) => ModelLocator.FindModelsDirectory(_settings.ModelsDirectory, file) is { } d
        ? Path.Combine(d, file)
        : throw new FileNotFoundException($"Couldn't find {file}. Restart Yap-o-Matic to download it, " +
                                          "or set ModelsDirectory in the settings file.");

    /// <summary>The engine the settings ask for, by <see cref="ISpeechEngine.Name"/>: Whisper until Parakeet is downloaded.</summary>
    string WantedEngine() => SpeechEngines.Resolve(_settings.Engine, WhisperOffered, ParakeetDownloaded);

    bool ParakeetDownloaded => ParakeetTranscriber.FindDirectory(_settings.ModelsDirectory) is not null;

    /// <summary>
    /// Whisper runs only on an NVIDIA graphics card: there's a driver, and CUDA hasn't failed to start in
    /// this run (a card too old for it, a broken driver). It's tried again at the next start.
    /// </summary>
    bool WhisperOffered => Downloads.HasNvidiaDriver() && !_whisperFailed;
    bool _whisperFailed;

    /// <summary>
    /// Loads the engine of that name. A Whisper choice reuses the model of a Whisper that's already loaded
    /// (only the beam differs), so that's immediate; otherwise slow: call off the UI thread.
    /// </summary>
    ISpeechEngine LoadEngine(string name, IEnumerable<ISpeechEngine> loaded)
    {
        if (SpeechEngines.IsParakeet(name))
            return ParakeetTranscriber.Load(ParakeetTranscriber.FindDirectory(_settings.ModelsDirectory)
                ?? throw new FileNotFoundException("The Parakeet speech engine isn't downloaded. Restart Yap-o-Matic to download it, " +
                                                   "or set ModelsDirectory in the settings file."), _settings.ExtraVocabulary);
        var beam = SpeechEngines.WhisperBeamSize(name);
        return loaded.OfType<Transcriber>().FirstOrDefault() is { } whisper ? whisper.WithBeam(beam) : LoadWhisper(beam);
    }

    async Task LoadModelsAsync()
    {
        _busy = true;
        SetState(DictationState.Loading, "Loading speech model…");
        try
        {
            var vadPath = Find(_settings.VadModel);
            var wanted = WantedEngine();
            if (SpeechEngines.IsParakeet(_settings.Engine) && !SpeechEngines.IsParakeet(wanted))
                Log.Info("Parakeet is picked but not downloaded; using Whisper");
            else if (!SpeechEngines.IsParakeet(_settings.Engine) && SpeechEngines.IsParakeet(wanted))
                Log.Info($"{_settings.Engine} is picked, but there's no NVIDIA graphics card; using Parakeet");

            var sw = Stopwatch.StartNew();
            var vad = _vad = await Task.Run(() => new SileroVad(vadPath));
            ISpeechEngine transcriber;
            try
            {
                transcriber = await Task.Run(() => LoadEngine(wanted, []));
            }
            catch (GpuUnavailableException ex)
            {
                // Not Whisper on the processor: that's ~12 s per message.
                Log.Error("Whisper couldn't use the graphics card; using Parakeet", ex);
                _whisperFailed = true;
                if (!ParakeetDownloaded)
                {
                    using var setup = new SetupForm([.. Downloads.Parakeet], gpu: false,
                        "Whisper couldn't start on this PC's NVIDIA graphics card, so Yap-o-Matic will use the Parakeet speech engine, " +
                        "which runs on the processor. It needs these files.");
                    setup.ShowDialog();
                    if (!setup.Completed) throw;
                }
                sw.Restart();
                transcriber = await Task.Run(() => LoadEngine(SpeechEngines.Parakeet, []));
                Balloon("Using Parakeet", "Whisper couldn't start on the graphics card, so Yap-o-Matic is using the Parakeet engine. " +
                                          "\"Open log\" in this menu has the details.", ToolTipIcon.Warning);
            }
            _transcriber = transcriber;
            Log.Info($"Loaded {transcriber.Name} ({Path.GetFileName(transcriber.ModelPath)}) on {transcriber.Backend} in {sw.ElapsedMilliseconds} ms");
            if (_settings.DebugRecordings && _settings.DebugShadowEngine) await LoadShadowsAsync(transcriber);
            _beeper.WarmUp();
            _controller = new DictationController(_settings, new WowDelivery(_settings), _discord, transcriber, vad, _beeper, _ui, _shadows);
            _controller.StateChanged += s =>
            {
                SetState(s, StatusText(s));
                switch (s)
                {
                    case DictationState.Listening:
                        NoteWowWindow();
                        var box = AddonBox();
                        _overlay.BoxPlace = box.Place;
                        _overlay.WowUnitsTall = box.UiHeight;
                        _overlay.WowUiScale = ReadUiScale();
                        _overlay.ShowListening();
                        break;
                    case DictationState.Transcribing: _overlay.ShowTranscribing(); break;
                    default: _overlay.ShowIdle(); break;
                }
            };
            _controller.Finished += AddRecent;
            // The label goes as the text reaches WoW: the message shows in chat (or in the addon's confirm box,
            // which opens where the label was), and the addon may still refuse it, so the app has nothing to add.
            _controller.Sent += text =>
            {
                var confirms = AddonConfirms();
                _overlay.Clear();
                // What the box now holds: all of it in confirm mode, else past the first message of a long one.
                // Nothing, when the addon will refuse the text (no channel word, say): the talk key then talks again.
                var lines = ChatLines.Build(text).Count;
                if (AddonRefuses(text)) { Log.Info("No confirm box: the addon will refuse this text"); lines = 0; }
                _confirmKeys.Arm(confirms ? lines : lines - 1);
            };
            _controller.Level += _overlay.SetLevel;
            _controller.Notice += msg =>
            {
                // The overlay shows it over the game; balloons are the fallback when it's off.
                if (_overlay.Position == "Off") Balloon("Yap-o-Matic", msg, ToolTipIcon.Info);
                else _overlay.ShowProblem(msg);
            };
            ApplySettings();
            ModelReady?.Invoke();
        }
        catch (Exception ex)
        {
            Log.Error("Startup failed", ex);
            SetState(DictationState.Error, "Error: " + ex.Message);
            Balloon("Yap-o-Matic couldn't start", ex.Message, ToolTipIcon.Error);
            StartupError = ex.Message;
            ModelReady?.Invoke();
        }
        finally { _busy = false; }
    }

    /// <summary>
    /// Debug recordings: the other engine choice (Parakeet beside Whisper, or Whisper beside Parakeet),
    /// for comparing on every clip. Into <see cref="_shadows"/> once loaded, so a failure keeps the main one.
    /// </summary>
    async Task LoadShadowsAsync(ISpeechEngine main)
    {
        try
        {
            var sw = Stopwatch.StartNew();
            await Task.Run(() =>
            {
                if (!WhisperOffered) return; // Parakeet is the only engine here
                if (main is not Transcriber) _shadows.Add(LoadEngine(SpeechEngines.WhisperBeam5, []));
                else if (ParakeetDownloaded) _shadows.Add(LoadEngine(SpeechEngines.Parakeet, []));
                else Log.Info("Debug: Parakeet isn't downloaded, so it doesn't run in the background");
            });
            Log.Info($"Debug: loaded {string.Join(", ", _shadows.Select(s => $"{s.Name} on {s.Backend}"))} in {sw.ElapsedMilliseconds} ms to run in the background");
        }
        catch (Exception ex)
        {
            Log.Error("Debug: couldn't load every background engine", ex);
        }
    }

    Transcriber LoadWhisper(int beamSize)
    {
        // On the graphics card or not at all (GpuUnavailableException): the callers turn to Parakeet.
        var file = Downloads.WhisperFile(_settings.Model, f => ModelLocator.FindModelsDirectory(_settings.ModelsDirectory, f) is not null);
        return Transcriber.Load(new TranscriberOptions(Find(file), UseGpu: true, _settings.Language, _settings.ExtraVocabulary,
            beamSize, GpuOnly: true));
    }

    bool _switching;

    /// <summary>
    /// Changes to the engine the settings now ask for, without a restart. The engine in use keeps taking
    /// dictations while the new one loads; the change lands between dictations, then the old one is unloaded.
    /// With the debug background engines the new one is already loaded, and the old one joins them.
    /// </summary>
    async Task SwitchEngineAsync()
    {
        if (_switching || _transcriber is null || _controller is null) return;
        _switching = true;
        var want = "";
        try
        {
            // Again if the setting changed while the last one loaded.
            while ((want = WantedEngine()) != _transcriber.Name)
            {
                var old = _transcriber;
                var sw = Stopwatch.StartNew();
                var debug = _shadows.Count > 0;
                var next = _shadows.FirstOrDefault(s => s.Name == want);
                var how = next is null ? "loaded" : "already loaded";
                if (next is null)
                {
                    var (name, loaded) = (want, _shadows.Prepend(old).ToList());
                    next = await Task.Run(() => LoadEngine(name, loaded));
                }
                _shadows.Remove(next);
                if (debug) _shadows.Add(old);
                await _controller.SetEnginesAsync(next, [.. _shadows]);
                _transcriber = next;
                if (!debug) await Task.Run(old.Dispose);
                Log.Info($"Switched from {old.Name} to {next.Name} on {next.Backend} ({how}) in {sw.ElapsedMilliseconds} ms");
                Balloon("Speech engine", $"Now using {next.Name}.", ToolTipIcon.Info);
            }
        }
        catch (Exception ex)
        {
            if (ex is GpuUnavailableException) _whisperFailed = true; // not tried again in this run
            Log.Error($"Couldn't switch to {want}", ex);
            Balloon("Couldn't switch the speech engine", $"Still using {_transcriber.Name}: {ex.Message}", ToolTipIcon.Error);
        }
        finally
        {
            _switching = false;
        }
    }

    /// <summary>
    /// Tells the loaded Whisper engines a changed speech language, between dictations, without reloading them.
    /// Parakeet works the language out itself. An engine loaded later gets it from the settings.
    /// </summary>
    async Task ApplyLanguageAsync()
    {
        var language = _settings.Language;
        foreach (var engine in _shadows.Prepend(_transcriber).OfType<Transcriber>().ToList())
        {
            if (engine.Language == language) continue;
            try
            {
                await Task.Run(() => engine.SetLanguageAsync(language));
                Log.Info($"{engine.Name}: speech language now {language}");
            }
            catch (Exception ex) { Log.Error($"{engine.Name}: couldn't change the speech language to {language}", ex); }
        }
    }

    /// <summary>(Re)reads settings and (re)registers hotkeys; a different speech engine is switched to.</summary>
    void ApplySettings()
    {
        var autoUpdate = _settings.AutoUpdate;
        _settings = LoadSettings();
        if (_settings.AutoUpdate && !autoUpdate) CheckForUpdate(); // just turned on: not in up to 4 hours
        _appliedWriteTime = File.GetLastWriteTimeUtc(SettingsStore.DefaultPath);
        _wow = default; // the game's folder may have changed
        _beeper.Enabled = _settings.Sounds;
        _overlay.Position = _settings.OverlayPosition;
        _overlay.Style = _settings.OverlayStyle;
        if (_overlay.Position == "Off") _overlay.Hide();
        _debugMenu.Visible = _settings.DebugRecordings;
        ReportUnknownSettings();
        SetState(_state, _statusItem.Text ?? ""); // the tooltip says when debug recordings are on
        _hotkeys.UnregisterAll();
        if (_controller is null) return;

        try
        {
            _discord.Configure(_settings);
            var delivery = new WowDelivery(_settings);
            _delivery = delivery;
            _overlay.GameArea ??= () => NativeInput.ClientArea(_wowWindow);
            _controller.Reconfigure(_settings, delivery);
            // With the window open, its Game page already says so.
            if (delivery.Install is { } install)
            {
                _flavor = install.FlavorDirectory;
                _overlay.WowUiScale = ReadUiScale();
                InstallAddonIfNeeded(install.FlavorDirectory);
            }
            else if (_settingsForm is not { IsDisposed: false })
                Balloon("WoW: Forever not found", "Double-click the tray icon and pick the game's folder on the Game page.", ToolTipIcon.Warning);

            var main = HotkeyBinding.Parse(_settings.Hotkey);
            _hotkeyDisplay = main.Display;
            if (!_hotkeys.Register(MainHotkeyId, main))
                throw new InvalidOperationException($"{main.Display} is already used by another program. Pick another Hotkey in the settings file.");

            if (!string.IsNullOrWhiteSpace(_settings.CancelHotkey))
            {
                var cancel = HotkeyBinding.Parse(_settings.CancelHotkey);
                if (!_hotkeys.Register(CancelHotkeyId, cancel))
                    Balloon("Cancel hotkey unavailable", $"{cancel.Display} is used by another program.", ToolTipIcon.Warning);
            }
            SetState(_controller.State, StatusText(_controller.State)); // a dictation may be running (window closed mid-dictation)
            _ = SwitchEngineAsync();
            _ = ApplyLanguageAsync();
            Log.Info($"Ready. Hotkey {main.Display}, mic '{_settings.Microphone ?? "default"}', " +
                     $"silence {_settings.SilenceTimeoutMs} ms, Discord {_settings.DiscordMode} {_settings.DiscordKey}");
        }
        catch (Exception ex)
        {
            Log.Error("Settings problem", ex);
            SetState(DictationState.Error, ex.Message);
            Balloon("Settings problem", ex.Message, ToolTipIcon.Error);
        }
    }

    string _unknownReported = "";

    /// <summary>Names in the settings file this version doesn't use: kept in the file, but said once, as they're usually a typo.</summary>
    void ReportUnknownSettings()
    {
        var names = string.Join(", ", _settings.Unknown?.Keys.Order() ?? Enumerable.Empty<string>());
        if (names == _unknownReported) return;
        _unknownReported = names;
        if (names.Length == 0) return;
        Log.Info($"Settings file has names this version doesn't use (kept as they are): {names}");
        Balloon("Unknown setting", $"{names} isn't a setting in Yap-o-Matic {Version}. It's left in the file; check the spelling.", ToolTipIcon.Warning);
    }

    internal static string BundledAddon => Path.Combine(AppContext.BaseDirectory, "addon", AddonInstaller.Name);

    string? _protocolWarned;

    /// <summary>Installs or updates the addon that ships with this build (never through a link, never over a newer copy).</summary>
    void InstallAddonIfNeeded(string flavor)
    {
        try
        {
            var state = AddonInstaller.State(BundledAddon, flavor);
            if (state is AddonState.Newer or AddonState.Linked)
            {
                // Left alone (never downgraded); said once if it's too old a protocol to work with this app.
                if (AddonInstaller.BelowProtocol(flavor) && _protocolWarned != flavor)
                {
                    _protocolWarned = flavor;
                    Log.Info($"The addon in {AddonInstaller.Target(flavor)} speaks protocol {AddonInstaller.Protocol(AddonInstaller.Target(flavor)) ?? 0}; this app needs {AddonInstaller.MinProtocol}");
                    Balloon("Addon too old for this app", "Reinstall the addon from Yap-o-Matic's Game page, or update it in your addon manager.", ToolTipIcon.Warning);
                }
                return;
            }
            if (state is not (AddonState.NotInstalled or AddonState.Outdated)) return;
            AddonInstaller.Install(BundledAddon, flavor);
            Log.Info($"{(state == AddonState.NotInstalled ? "Installed" : "Updated")} the addon in {AddonInstaller.Target(flavor)}");
            Balloon(state == AddonState.NotInstalled ? "Addon installed" : "Addon updated",
                "Type /reload in WoW (or restart it) to load the Yap-o-Matic addon.", ToolTipIcon.Info);
        }
        catch (Exception ex)
        {
            Log.Error("Couldn't install the addon", ex);
            Balloon("Couldn't install the addon", ex.Message, ToolTipIcon.Warning);
        }
    }

    string? _flavor;
    WowDelivery? _delivery;
    IntPtr _wowWindow;

    /// <summary>WoW's window, when it's the one in front as a dictation starts: the label is placed and sized in it.</summary>
    void NoteWowWindow()
    {
        if (_delivery?.Install is { } install
            && string.Equals(NativeInput.ForegroundProcessPath(), install.ExePath, StringComparison.OrdinalIgnoreCase))
            _wowWindow = NativeInput.ForegroundWindow();
    }
    (string Signature, AddonNames.BoxSettings Box) _box = ("", new(false, null));

    /// <summary>
    /// The addon's confirm mode and where its box opens, from its saved settings (re-read when WoW saves them
    /// again: at /reload or logout).
    /// </summary>
    AddonNames.BoxSettings AddonBox()
    {
        if (_flavor is null) return _box.Box;
        try
        {
            var signature = string.Join("|", AddonNames.Files(_flavor).Select(f => f.FullName + "@" + f.LastWriteTimeUtc.Ticks));
            if (signature != _box.Signature) _box = (signature, AddonNames.ReadBox(_flavor));
        }
        catch (Exception ex) { Log.Error("Couldn't read the addon's settings", ex); }
        return _box.Box;
    }

    bool AddonConfirms() => AddonBox().Confirm;

    // The addon's Parse.lua with the player's saved settings, re-read when WoW saves them again.
    (string Signature, AddonLua? Lua) _addonParse = ("", null);

    /// <summary>
    /// Will the addon refuse this text, so no confirm box opens? By its own Parse.lua and the channel words and
    /// default channel saved at the last /reload or logout. False when that can't be told.
    /// </summary>
    bool AddonRefuses(string text)
    {
        if (_flavor is null) return false;
        try
        {
            var files = AddonNames.Files(_flavor).OrderByDescending(f => f.LastWriteTimeUtc).ToList();
            var signature = string.Join("|", files.Select(f => f.FullName + "@" + f.LastWriteTimeUtc.Ticks));
            if (_addonParse.Lua is null || signature != _addonParse.Signature)
            {
                var lua = new AddonLua(Path.Combine(AppContext.BaseDirectory, "addon", "YapOMatic", "Parse.lua"));
                if (files.Count > 0) lua.UseSaved(File.ReadAllText(files[0].FullName));
                _addonParse = (signature, lua);
            }
            return _addonParse.Lua!.Kind(text, saved: true) != "message";
        }
        catch (Exception ex)
        {
            Log.Error("Couldn't check the text with the addon's settings", ex);
            return false;
        }
    }

    readonly ConfirmKeys _confirmKeys;

    bool WowInFront() => _delivery?.Install is { } install
        && string.Equals(NativeInput.ForegroundProcessPath(), install.ExePath, StringComparison.OrdinalIgnoreCase);


    /// <summary>
    /// WoW's UI Scale from its Config.wtf, for the label's size. Read again as each dictation starts: the game
    /// writes the file when you log out or exit, so a changed UI Scale reaches the label at the next login.
    /// </summary>
    double? ReadUiScale() => _flavor is null ? null : WowConfig.UiScale(_flavor);

    SettingsForm? _settingsForm;

    void ShowSettings()
    {
        if (_settingsForm is { IsDisposed: false }) { _settingsForm.Activate(); return; }
        if (_guide is { IsDisposed: false }) { _guide.Activate(); return; } // both write the settings file
        // Hotkeys stay on: the window pauses them only while a key is being changed.
        var current = LoadSettings();
        _settingsForm = new SettingsForm(current, overlay: _overlay, whisperOffered: WhisperOffered, host: this);
        _settingsForm.FormClosed += (_, _) =>
        {
            _settingsForm.Dispose();
            _settingsForm = null;
            ApplySettings(); // re-registers the hotkeys either way, and switches to a newly picked or downloaded engine
        };
        _settingsForm.Show();
        _settingsForm.Activate();
        CheckAwake(); // the window shows the engine's state, so it wakes it
    }

    GuideForm? _guide;

    void ShowGuide()
    {
        if (_guide is { IsDisposed: false }) { _guide.Activate(); return; }
        if (_settingsForm is { IsDisposed: false }) { _settingsForm.Activate(); return; } // both write the settings file
        _guide = new GuideForm(host: this);
        _guide.FormClosed += (_, _) => { _guide.Dispose(); _guide = null; };
        _guide.Show();
        _guide.Activate();
        CheckAwake(); // the guide tests dictation, so it wakes it
    }

    /// <summary>Newest first, the last 10, in memory only (the log keeps the full history). Click copies the text.</summary>
    void AddRecent(DictationOutcome o)
    {
        var shown = o.Text is null ? null : "\"" + (o.Text.Length > 60 ? o.Text[..57] + "…" : o.Text) + "\"";
        var label = $"{o.At:HH:mm} " + (o.Ok ? $"✓ {shown}" : $"✗ {o.Result}" + (shown is null ? "" : $": {shown}"));
        var item = new ToolStripMenuItem(label.Replace("&", "&&")) { Enabled = o.Text is not null };
        if (o.Text is { } text) item.Click += (_, _) => Clipboard.SetText(text);
        _recent.DropDownItems.Insert(0, item);
        while (_recent.DropDownItems.Count > 10)
        {
            var old = _recent.DropDownItems[10];
            _recent.DropDownItems.RemoveAt(10);
            old.Dispose();
        }
        _recent.Enabled = true;
        _recentOutcomes.Insert(0, o);
        if (_recentOutcomes.Count > 10) _recentOutcomes.RemoveAt(10);
        StatusChanged?.Invoke();
    }

    string StatusText(DictationState s) => s switch
    {
        DictationState.Idle => $"Ready — press {_hotkeyDisplay} to dictate",
        DictationState.Listening => "Listening…",
        DictationState.Transcribing => "Transcribing…",
        _ => s.ToString(),
    };

    DictationState _state = DictationState.Loading;

    void SetState(DictationState s, string text)
    {
        _state = s;
        _tray.Icon = _icons[s];
        _statusItem.Text = text;
        var rec = _settings.DebugRecordings ? " (debug recordings on)" : "";
        _tray.Text = ($"Yap-o-Matic {Version}{rec}: " + text) is var t && t.Length > 127 ? t[..127] : t;
        StatusChanged?.Invoke();
    }

    async Task ReplayLast()
    {
        if (_controller is null) return;
        try
        {
            var r = await _controller.ReplayLastAsync();
            if (r is not { } x) { Balloon("Replay", "Nothing to replay: no recordings yet, or a dictation is running.", ToolTipIcon.Info); return; }
            Balloon($"Replay with {_transcriber?.Name}", $"Now: \"{x.Now}\"\nThen ({x.Then.Engine}): \"{x.Then.Text}\"", ToolTipIcon.Info);
        }
        catch (Exception ex)
        {
            Log.Error("Debug: replay failed", ex);
            Balloon("Replay failed", ex.Message, ToolTipIcon.Error);
        }
    }

    /// <summary>Moves an open menu clear of the taskbar, on whichever edge of the screen it is.</summary>
    static void KeepInWorkingArea(ToolStripDropDown menu)
    {
        var b = menu.Bounds;
        var work = Screen.FromPoint(Cursor.Position).WorkingArea;
        var x = Math.Clamp(b.X, work.Left, Math.Max(work.Left, work.Right - b.Width));
        var y = Math.Clamp(b.Y, work.Top, Math.Max(work.Top, work.Bottom - b.Height));
        if (x != b.X || y != b.Y) menu.Location = new Point(x, y);
    }

    void Balloon(string title, string text, ToolTipIcon icon) =>
        _tray.ShowBalloonTip(3000, title, text.Length == 0 ? " " : text, icon);

    internal static void Open(string path)
    {
        if (!File.Exists(path)) File.WriteAllText(path, "");
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _watcher?.Dispose();
            _reloadTimer.Dispose();
            _wakeTimer.Dispose();
            _updateTimer.Dispose();
            _controller?.Dispose();
            _hotkeys.Dispose();
            _overlay.Dispose();
            _confirmKeys.Dispose();
            foreach (var s in _shadows) s.Dispose();
            _transcriber?.Dispose();
            _vad?.Dispose();
            _tray.Visible = false;
            _tray.Dispose();
            foreach (var i in _icons.Values) i.Dispose();
        }
        base.Dispose(disposing);
    }
}
