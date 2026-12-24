using YapOMatic.Core;
using static YapOMatic.Ui;

namespace YapOMatic;

/// <summary>What the main window needs from the running app, beyond what the setup guide does.</summary>
interface IAppHost : IGuideHost
{
    DictationState State { get; }
    /// <summary>The tray menu's status line: "Ready — press …", or what went wrong.</summary>
    string StatusLine { get; }
    /// <summary>The last few dictations, newest first.</summary>
    IReadOnlyList<DictationOutcome> Recent { get; }
    /// <summary>The state or the recent list changed.</summary>
    event Action? StatusChanged;
    /// <summary>Closes this window and opens the setup guide.</summary>
    void OpenGuide();
    UpdateStatus Update { get; }
    event Action? UpdateChanged;
    /// <summary>Looks for a newer version and downloads it.</summary>
    void CheckForUpdate();
    /// <summary>Closes the app, installs the downloaded update and starts it again. False (and nothing happens) during a dictation.</summary>
    bool InstallUpdate();
}

/// <summary>
/// The app's window (double-click the tray icon): a header that says whether it's ready and how to talk, folder
/// tabs (a Home page with a checklist and what was sent, then a page per topic) and a status bar. Every change
/// is saved to the settings file as it's made, onto the file as it is on disk (hand edits survive), and applied
/// straight away.
/// </summary>
sealed class SettingsForm : HeaderlessForm
{
    readonly DictationSettings _s;
    readonly string _path;
    readonly Overlay? _overlayWindow;
    readonly IAppHost? _host;
    readonly System.Windows.Forms.Timer _saveTimer = new() { Interval = 400 };
    readonly System.Windows.Forms.Timer _savedTimer = new() { Interval = 2500 };
    bool _loading = true;

    // Pages, and the tab that opens each.
    readonly Notebook _book;
    readonly Dictionary<NavItem, Control> _pages = [];
    readonly int _pageWidth = S(760);
    static int PagePad => S(18);
    static int Outer => S(22);

    // Header and status bar
    readonly Panel _header;
    readonly StatusPill _pill;
    readonly Label _barState, _barEngine, _saveState;

    // Talking
    readonly HotkeyEditor _hotkey;
    readonly HotkeyEditor _cancel;
    readonly Row _hotkeyRow, _cancelRow;
    readonly ComboBox _mic = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = S(260) };
    readonly LevelMeter _level;
    readonly Button _test = new() { Text = "Test", AutoSize = true };
    MicRecorder? _preview;
    readonly Slider _silence, _noSpeech, _maxLength;
    // Sliders moved in this window. Only those are saved: a hand-edited value outside a slider's range or
    // between its steps stays as it is until that slider is moved.
    readonly HashSet<Slider> _moved = [];
    readonly Row _silenceRow, _noSpeechRow, _maxLengthRow;
    readonly ToggleSwitch _sounds, _startup;

    // Discord
    readonly DiscordPicker _discord;
    readonly ToggleSwitch _discordOn;
    readonly Control _discordSteps;
    readonly Row _bindStep;
    readonly Button _press = new() { AutoSize = true };

    // Game
    readonly WowPicker _wow;
    readonly Row _wowRow, _addonRow;
    readonly ComboBox _overlay = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = S(190) };
    readonly ComboBox _language = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = S(190) };
    readonly List<string> _languageCodes = [];
    bool _languageChanged;
    static readonly (string Value, string Text)[] OverlayPositions = [("Game", "On"), ("Off", "Off (notifications instead)")];
    readonly ComboBox _overlayStyle = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = S(190) };
    static readonly (string Value, string Text)[] OverlayStyles = [("Modern", "Modern"), ("Classic", "Classic")];

    // Speech
    readonly EnginePicker _engine;
    readonly List<(string Value, RadioDot Dot)> _engineChoices = [];
    readonly ToggleSwitch _fixTerms;

    // Advanced
    readonly ToggleSwitch _autoUpdate;
    readonly Row _updateRow;
    readonly Button _updateButton;

    // Home
    readonly Label _statusTitle;
    readonly FlowLayoutPanel _statusLine;
    readonly CheckLine _homeMic, _homeWow, _homeDiscord, _homeEngine;
    Card _checks = null!;
    readonly RecentTable _recent;
    readonly Label _recentHint;
    NavItem _homeItem = null!, _talkItem = null!, _discordItem = null!, _gameItem = null!, _speechItem = null!;

    public SettingsForm(DictationSettings settings, string? path = null, Overlay? overlay = null, bool whisperOffered = true, IAppHost? host = null)
    {
        _s = settings;
        _path = path ?? SettingsStore.DefaultPath;
        _overlayWindow = overlay;
        _host = host;
        _discord = new DiscordPicker(_s.DiscordMode, _s.DiscordKey, discordPath: false);
        _wow = new WowPicker(_s.WowPath, _s.WowProductCode);
        _engine = new EnginePicker(_s.Engine, _s.ModelsDirectory, whisperOffered);

        Text = "Yap-o-Matic";
        Font = _t.Body;
        BackColor = _t.Window;
        ForeColor = _t.Text;
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ShowInTaskbar = true;
        Icon = AppIcons.App(); // for the taskbar and Alt+Tab
        ShowIcon = false;      // Windows' title bar is taken away (WndProc): the header is the top of the window

        // ---- frame: the header (logo, state, how to talk), the tabs and their page, the status bar
        _header = new Panel { Dock = DockStyle.Top, BackColor = _t.Panel };
        // The goblin over the wordmark, as tall as the header allows.
        var logo = new ArtBox(AppIcons.Combo()) { BackColor = _t.Panel };
        logo.Size = new Size((int)Math.Round(S(104) / logo.Aspect), S(104));
        _statusTitle = new Label { AutoSize = true, Font = _t.Title, ForeColor = _t.Text, UseMnemonic = false };
        _statusLine = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = Padding.Empty };
        _pill = new StatusPill(_t);
        _header.Controls.AddRange([logo, _statusTitle, _statusLine, _pill]);
        _header.Height = logo.Height + 2 * S(10);
        UseAsTitleBar(_header);
        void PlaceHeader()
        {
            var h = _header.Height;
            logo.Location = new Point(Outer, (h - logo.Height) / 2);
            var textH = _statusTitle.Height + S(6) + _statusLine.Height;
            _statusTitle.Location = new Point(logo.Right + S(20), (h - textH) / 2);
            _statusLine.Location = new Point(_statusTitle.Left, _statusTitle.Bottom + S(6));
            _pill.Location = new Point(_header.ClientSize.Width - Outer - _pill.Width, (h - _pill.Height) / 2);
        }
        _header.Resize += (_, _) => PlaceHeader();
        foreach (Control c in new Control[] { _statusTitle, _statusLine, _pill }) c.SizeChanged += (_, _) => PlaceHeader();
        _header.Paint += (_, e) => { using var pen = new Pen(_t.Border); e.Graphics.DrawLine(pen, 0, _header.Height - 1, _header.Width, _header.Height - 1); };

        var bar = new StatusBar(_t) { Dock = DockStyle.Bottom };
        _barState = bar.Add("Ready");
        _barEngine = bar.Add("");
        _saveState = bar.Add("Changes save as you go");
        bar.Add($"v{TrayApp.Version}");

        var middle = new Panel { Dock = DockStyle.Fill, BackColor = _t.Window, Padding = new Padding(Outer, S(16), Outer, S(14)) };
        _book = new Notebook(_t) { Dock = DockStyle.Fill };
        middle.Controls.Add(_book);
        Controls.Add(middle);
        Controls.Add(_header);
        Controls.Add(bar);

        // ---- Talking
        _hotkey = new HotkeyEditor(_t, allowNone: false);
        _cancel = new HotkeyEditor(_t, allowNone: true);
        _hotkeyRow = new Row(_t, "Talk key", "Press it and talk. It stops listening when you pause, or when you press it again. " +
                                                   "With Confirm before sending on in game, it also sends the box (press it twice to drop it).", glyph: Glyph.Keyboard, right: _hotkey);
        _cancelRow = new Row(_t, "Throw-away key", "Throws the message away while you're talking. Backspace while changing it sets none.", glyph: Glyph.Cross, right: _cancel);
        _level = new LevelMeter(_t) { Margin = new Padding(0, S(11), S(12), 0) };
        _silence = new Slider(_t) { Minimum = 0.5, Maximum = 5, Step = 0.1 };
        _noSpeech = new Slider(_t) { Minimum = 1, Maximum = 30, Step = 1 };
        _maxLength = new Slider(_t) { Minimum = 5, Maximum = 120, Step = 5 };
        _silenceRow = new Row(_t, "Stop listening after a pause of", "", glyph: Glyph.Clock, right: new SliderInput(_t, _silence, "Stop listening after a pause of", "seconds"));
        _noSpeechRow = new Row(_t, "Stop if I don't start talking within", "", glyph: Glyph.Clock, right: new SliderInput(_t, _noSpeech, "Stop if I don't start talking within", "seconds"));
        _maxLengthRow = new Row(_t, "Longest message", "", glyph: Glyph.Clock, right: new SliderInput(_t, _maxLength, "Longest message", "seconds"));
        _sounds = new ToggleSwitch(_t);
        _startup = new ToggleSwitch(_t);
        _fixTerms = new ToggleSwitch(_t);
        _autoUpdate = new ToggleSwitch(_t);
        _updateButton = Button("Check now", UpdateClicked);
        _updateRow = new Row(_t, $"Version {TrayApp.Version}", "", glyph: Glyph.Sync, right: _updateButton);

        // ---- Discord
        _discordOn = new ToggleSwitch(_t);
        _discord.Key.Width = S(90);
        _discord.Key.Font = _t.Body;
        _bindStep = new Row(_t, "", "", left: new Badge(_t, S(28)).SetNumber(Tone.Accent, 2), right: _press);

        // ---- Game
        _wowRow = new Row(_t, "", "", left: new Badge(_t, S(28)));
        _addonRow = new Row(_t, "Yap-o-Matic addon", "", glyph: Glyph.Puzzle, right: _wow.AddonButton);

        // ---- Home
        _homeMic = new CheckLine(_t, "Microphone", () => Open(_talkItem));
        _homeWow = new CheckLine(_t, "WoW: Forever", () => Open(_gameItem));
        _homeDiscord = new CheckLine(_t, "Discord", () => Open(_discordItem));
        _homeEngine = new CheckLine(_t, "Speech", () => Open(_speechItem));
        _recent = new RecentTable(_t) { Margin = new Padding(S(14), S(4), S(14), S(4)) };
        _recentHint = new Label { Text = "Click a line to copy it again.", AutoSize = true, Font = _t.Small, ForeColor = _t.SubText, UseMnemonic = false, Margin = new Padding(S(14), S(4), S(14), S(8)) };
        _recent.Copy += text =>
        {
            try { Clipboard.SetText(text); _recentHint.Text = "Copied. Paste it with Ctrl+V."; _recentHint.ForeColor = _t.Good; }
            catch (Exception ex) { Log.Error("Copy failed", ex); }
        };

        _discordSteps = BuildPages(whisperOffered);
        // Pages are only in the window while open, so each is styled on its own.
        ButtonSkin.ApplyAll(this, _t);
        foreach (var page in _pages.Values) ButtonSkin.ApplyAll(page, _t);
        LoadValues();
        Wire();
        _loading = false;
        RefreshAll();
        Open(_homeItem);
    }

    // ================================================================ pages

    Control BuildPages(bool whisperOffered)
    {
        _homeItem = Page("Home", p =>
        {
            _checks = new Card(_t, _pageWidth / 2, "Everything's hooked up").Add(_homeMic, _homeWow, _homeDiscord, _homeEngine);
            var tips = new Card(_t, _pageWidth / 2, "Tips").Add(
                TipText("Start with a channel word and a short pause: “Guild, …”, “Party, …” or “Whisper Thrall, …”."),
                TipText("Changed your mind? Press your throw-away key, or end with “cancel”."));
            var buttons = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Margin = new Padding(S(14), S(8), S(14), S(8)) };
            if (_host is not null)
            {
                var guide = Button("Setup guide", () => _host.OpenGuide());
                ButtonSkin.Apply(guide, _t, primary: true);
                guide.Margin = new Padding(0, 0, S(8), 0);
                buttons.Controls.Add(guide);
            }
            buttons.Controls.Add(Button("Change keys…", () => Open(_talkItem)));
            tips.Add(buttons);
            p.Controls.Add(new Columns(_checks, tips) { LeftShare = 0.58 });
            p.Controls.Add(new Card(_t, _pageWidth, "What you said lately").Add(_recent, _recentHint));
        });

        _talkItem = Page("Talking", p =>
        {
            p.Controls.Add(new Card(_t, _pageWidth, "Keys").Add(_hotkeyRow, _cancelRow));
            var testFlow = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = Padding.Empty };
            testFlow.Controls.AddRange([_level, _test]);
            p.Controls.Add(new Card(_t, _pageWidth, "Microphone").Add(
                new Row(_t, "Microphone", null, glyph: Glyph.Mic, right: _mic),
                new Row(_t, "Check it hears you", "Click Test and say something: the bar should jump as you speak.", glyph: Glyph.Volume, right: testFlow)));
            p.Controls.Add(new Card(_t, _pageWidth, "Timing").Add(_silenceRow, _noSpeechRow, _maxLengthRow));
            var place = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = Padding.Empty };
            _overlay.Margin = new Padding(0, S(4), S(8), 0);
            place.Controls.Add(_overlay);
            p.Controls.Add(new Card(_t, _pageWidth, "While you talk").Add(
                new Row(_t, "Beep when listening starts and stops", null, glyph: Glyph.Volume, right: _sounds),
                new Row(_t, "Status on screen", "A small label over the game: listening (with your mic level), working, or what went wrong. " +
                                                "Clicks go through it. It shows where the addon's confirm box opens: to move both, type /yom move in WoW. " +
                                                "Needs WoW in Windowed (Fullscreen) mode, its default.", glyph: Glyph.Screen, right: place),
                new Row(_t, "Status look", "Modern: a rounded label with the goblin. Classic: the flat bar from before.", glyph: Glyph.Screen, right: _overlayStyle)));
        });

        _discordItem = Page("Discord", p =>
        {
            p.Controls.Add(new Card(_t, _pageWidth, "While you talk").Add(
                new Row(_t, "Mute me in Discord while I talk", "So your voice channel doesn't hear you talking to the game. You're unmuted as soon as the message is done.", glyph: Glyph.Headset, right: _discordOn)));
            p.Controls.Add(new Card(_t, _pageWidth, "Set it up in Discord, once").Add(
                new Row(_t, "The key Yap-o-Matic presses for you", "F13 to F24 aren't on any keyboard, so they never clash with yours. Type another key's name to use it instead.",
                    left: new Badge(_t, S(28)).SetNumber(Tone.Accent, 1), right: _discord.Key),
                _bindStep,
                new Row(_t, "Talk once to check", "Discord shows you muted while Yap-o-Matic listens, and unmuted when it's done.",
                    left: new Badge(_t, S(28)).SetNumber(Tone.Accent, 3))));
        });
        var discordSteps = _pages[_discordItem].Controls.Cast<Control>().Last();

        _gameItem = Page("Game", p =>
        {
            var folder = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = Padding.Empty };
            _wow.Path.Width = S(240);
            _wow.Path.Margin = new Padding(0, S(4), S(8), 0);
            _wow.Browse.Margin = Padding.Empty;
            folder.Controls.AddRange([_wow.Path, _wow.Browse]);
            p.Controls.Add(new Card(_t, _pageWidth, "WoW: Forever").Add(
                _wowRow,
                new Row(_t, "Game folder", "Leave it empty to find the game by itself.", glyph: Glyph.Folder, right: folder),
                _addonRow));
        });

        _speechItem = Page("Speech engine", p =>
        {
            var texts = new Dictionary<string, (string Title, string Sub)>
            {
                [SpeechEngines.WhisperBeam5] = ("Whisper", "The most accurate. Runs on your NVIDIA graphics card and understands about 100 languages."),
                [SpeechEngines.Parakeet] = ("Parakeet", "Runs on the processor, leaving the graphics card to the game. Understands English and 24 European languages."),
            };
            var card = new Card(_t, _pageWidth, "Which engine turns your voice into text");
            foreach (var value in _engine.Values.OrderBy(v => SpeechEngines.IsParakeet(v)))
            {
                var dot = new RadioDot(_t);
                var (title, sub) = texts.TryGetValue(value, out var x) ? x : (value, "");
                card.Add(new Row(_t, title, sub, left: dot).AsLink(() => PickEngine(value), chevron: false));
                _engineChoices.Add((value, dot));
            }
            if (!whisperOffered)
                card.Add(new Row(_t, "Whisper isn't offered on this PC", "It needs an NVIDIA graphics card.", glyph: Glyph.Info));
            var dl = new Row(_t, "Parakeet download", _engine.State.Text, glyph: Glyph.Download, right: _engine.Download);
            void ShowDownload()
            {
                dl.SetSub(_engine.State.Text, _engine.State.ForeColor);
                dl.Visible = !_engine.State.Text.StartsWith('✓'); // nothing to say once it's there
            }
            _engine.State.TextChanged += (_, _) => ShowDownload();
            _engine.State.ForeColorChanged += (_, _) => ShowDownload();
            ShowDownload();
            card.Add(dl);
            p.Controls.Add(card);
            p.Controls.Add(new Card(_t, _pageWidth, "Language").Add(
                new Row(_t, "Speech language", "The language you speak in. Whisper is told it; Parakeet works it out by itself. " +
                    "Channel words like \"Guild\" are in the addon's lists, where you can add your own.", glyph: Glyph.Speech, right: _language)));
            p.Controls.Add(new Card(_t, _pageWidth, "Game names").Add(
                new Row(_t, "Fix misheard game names (beta)",
                    "Before a message is sent, puts right a WoW name the speech engine got wrong, like “are you in Mogor” to Mulgore. " +
                    "A beta feature: it knows zones and places best so far, and could rarely change a word it shouldn't. English only.",
                    glyph: Glyph.Speech, right: _fixTerms)));
            p.Controls.Add(new Card(_t, _pageWidth, "Your own words").Add(
                new Row(_t, "Extra words and player names", "Add your guild's name, places and slang in the game: Options > AddOns > Yap-o-Matic.", glyph: Glyph.Speech)));
        });

        Page("Advanced", p =>
        {
            p.Controls.Add(new Card(_t, _pageWidth, "Starting and help").Add(
                new Row(_t, "Start Yap-o-Matic when I sign in to Windows", "So it's always ready when you play.", glyph: Glyph.Power, right: _startup),
                new Row(_t, "Setup guide", "Walks you through the microphone, the keys, Discord and a first message.", glyph: Glyph.Info,
                    right: _host is null ? null : Button("Open guide", () => _host.OpenGuide()))));
            p.Controls.Add(new Card(_t, _pageWidth, "Updates").Add(
                _updateRow,
                new Row(_t, "Update automatically", "Downloads new versions by itself and installs them while WoW isn't running, or the next time Yap-o-Matic starts.",
                    glyph: Glyph.Download, right: _autoUpdate)));
            p.Controls.Add(new Card(_t, _pageWidth, "Files").Add(
                new Row(_t, "Settings file", "A few rarely used settings are only in this file.", glyph: Glyph.Document, right: Button("Open", () => TrayApp.Open(_path))),
                new Row(_t, "Log", "What Yap-o-Matic did, for when something goes wrong.", glyph: Glyph.Document, right: Button("Open", () => TrayApp.Open(Log.PathName)))));
        });
        return discordSteps;
    }

    NavItem Page(string title, Action<Stack> build)
    {
        var page = new Stack(_pageWidth) { BackColor = _t.Panel, ForeColor = _t.Text, Padding = new Padding(0, 0, 0, S(8)) };
        build(page);
        var item = new NavItem(_t, title);
        item.Click += (_, _) => Open(item);
        _book.AddTab(item);
        _pages[item] = page;
        return item;
    }

    Label TipText(string text) =>
        new() { Text = text, AutoSize = true, Font = _t.Body, ForeColor = _t.SoftText, UseMnemonic = false, Margin = new Padding(S(14), S(4), S(14), S(4)) };

    void Open(NavItem item)
    {
        foreach (var n in _pages.Keys) n.Selected = n == item;
        var page = _pages[item];
        var content = _book.Page;
        if (page.Parent == content) return;
        content.SuspendLayout();
        content.Controls.Clear();
        content.AutoScrollPosition = Point.Empty;
        page.Location = new Point(PagePad - Notebook.Inset, PagePad - Notebook.Inset);
        content.Controls.Add(page);
        content.ResumeLayout();
        // The tray installs or updates the addon after loading, which can be after this window opened.
        if (item == _homeItem || item == _gameItem) _wow.Refresh();
        if (item == _homeItem) RefreshHome();
        if (item != _talkItem) StopPreview();
    }

    Button Button(string text, Action onClick)
    {
        var b = Ui.Button(text, onClick);
        b.Font = _t.Body;
        b.Margin = Padding.Empty;
        return b;
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        var work = Screen.FromPoint(Cursor.Position).WorkingArea;
        // The frame as it really is (no title bar): setting ClientSize would add a title bar's height.
        var frame = Frame;
        Size = new Size(2 * Outer + 2 * PagePad + _pageWidth + SystemInformation.VerticalScrollBarWidth + S(2),
            Math.Min(S(790), work.Height - frame.Height - S(40))) + frame;
        MinimumSize = new Size(Width, Math.Min(Height, S(420)));
        MaximumSize = new Size(Width, int.MaxValue);
        Location = new Point(work.Left + (work.Width - Width) / 2, work.Top + (work.Height - Height) / 2);
        ActiveControl = _homeItem;
        if (_host is null) return;
        _host.StatusChanged += OnStatusChanged;
        _host.UpdateChanged += OnUpdateChanged;
    }

    void OnUpdateChanged() { if (IsHandleCreated && !IsDisposed) RefreshUpdate(); }

    void OnStatusChanged() { if (IsHandleCreated && !IsDisposed) RefreshHome(); }

    // ================================================================ values

    void LoadValues()
    {
        _hotkey.Value = _s.Hotkey;
        _cancel.Value = _s.CancelHotkey;
        FillMics(_mic, _s.Microphone);
        _silence.Value = _s.SilenceTimeoutMs / 1000.0;
        _noSpeech.Value = _s.NoSpeechTimeoutMs / 1000.0;
        _maxLength.Value = _s.MaxRecordingMs / 1000.0;
        _sounds.Checked = _s.Sounds;
        _startup.Checked = StartWithWindows.Enabled;
        _fixTerms.Checked = _s.FixGameTerms;
        _autoUpdate.Checked = _s.AutoUpdate;
        // The offered languages, and one typed into the settings file that isn't among them, kept as it is.
        foreach (var (code, name) in SpeechLanguages.All) { _languageCodes.Add(code); _language.Items.Add(name); }
        if (!_languageCodes.Contains(_s.Language, StringComparer.OrdinalIgnoreCase)) { _languageCodes.Add(_s.Language); _language.Items.Add(_s.Language); }
        _language.SelectedIndex = _languageCodes.FindIndex(c => c.Equals(_s.Language, StringComparison.OrdinalIgnoreCase));
        foreach (var o in OverlayPositions) _overlay.Items.Add(o.Text);
        _overlay.SelectedIndex = _s.OverlayPosition == "Off" ? 1 : 0; // the old positions (Top center ...) all mean on
        foreach (var o in OverlayStyles) _overlayStyle.Items.Add(o.Text);
        _overlayStyle.SelectedIndex = Math.Max(0, Array.FindIndex(OverlayStyles, o => o.Value == _s.OverlayStyle));
        _discordOn.Checked = _discord.ModeValue != "Off";
    }

    void Wire()
    {
        _hotkey.CaptureStarted += () => _host?.PauseHotkeys();
        _cancel.CaptureStarted += () => _host?.PauseHotkeys();
        _hotkey.CaptureEnded += () => SaveNow();
        _cancel.CaptureEnded += () => SaveNow();
        string? lastTalk = _hotkey.Value, lastCancel = _cancel.Value;
        _hotkey.Changed += () =>
        {
            if (Same(_hotkey.Value, _cancel.Value)) { _hotkey.Value = lastTalk; Warn(_hotkeyRow, "That's the throw-away key. Pick another."); return; }
            lastTalk = _hotkey.Value;
            RefreshAll();
        };
        _cancel.Changed += () =>
        {
            if (Same(_hotkey.Value, _cancel.Value)) { _cancel.Value = lastCancel; Warn(_cancelRow, "That's the talk key. Pick another."); return; }
            lastCancel = _cancel.Value;
        };

        _mic.SelectedIndexChanged += (_, _) => { if (_preview is not null) StartPreview(); Changed(); };
        _test.Click += (_, _) => { if (_preview is null) StartPreview(); else StopPreview(); };
        foreach (var s in new[] { _silence, _noSpeech, _maxLength }) s.ValueChanged += () => { if (!_loading) _moved.Add(s); Changed(); };
        _sounds.CheckedChanged += Changed;
        _fixTerms.CheckedChanged += Changed;
        _autoUpdate.CheckedChanged += Changed;
        _startup.CheckedChanged += () =>
        {
            try { if (StartWithWindows.Enabled != _startup.Checked) StartWithWindows.Enabled = _startup.Checked; ShowSaved(); }
            catch (Exception ex) { Log.Error("Couldn't change Start with Windows", ex); }
        };

        _discordOn.CheckedChanged += DiscordChanged;
        _discord.Key.TextChanged += (_, _) => { RefreshDiscord(); Changed(); };
        _press.Click += async (_, _) => await PressDiscordKey();

        _wow.Path.TextChanged += (_, _) => Changed();
        _wow.AddonState.TextChanged += (_, _) => RefreshGame();
        _overlay.SelectedIndexChanged += (_, _) => Changed();
        _language.SelectedIndexChanged += (_, _) => { _languageChanged = true; Changed(); };
        _overlayStyle.SelectedIndexChanged += (_, _) => Changed();

        _saveTimer.Tick += (_, _) => SaveNow();
        _savedTimer.Tick += (_, _) => { _savedTimer.Stop(); _saveState.Text = "Changes save as you go"; _saveState.ForeColor = _t.SoftText; };
    }

    static bool Same(string? a, string? b) => a is not null && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    void Warn(Row row, string text)
    {
        var normal = row.Sub.Text;
        var color = row.Sub.ForeColor;
        row.SetSub(text, _t.Bad);
        var t = new System.Windows.Forms.Timer { Interval = 4000 };
        t.Tick += (_, _) => { t.Dispose(); if (!row.IsDisposed && row.Sub.Text == text) row.SetSub(normal, color); };
        t.Start();
    }

    void DiscordChanged()
    {
        _discord.Mode.SelectedIndex = _discordOn.Checked ? 0 : 1; // Push to Mute, or Off
        RefreshDiscord();
        Changed();
    }

    void PickEngine(string value)
    {
        _engine.Value = value;
        RefreshSpeech();
        Changed();
    }

    /// <summary>Something changed: refresh what depends on it and save shortly (sliders send many changes).</summary>
    void Changed()
    {
        if (_loading) return;
        RefreshAll();
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    void SaveNow()
    {
        _saveTimer.Stop();
        if (_hotkey.Value is null) return;
        // Onto the file as it is now, not as it was when this window opened: "Settings file" is one click away,
        // and hand edits made meanwhile must survive.
        var onDisk = SettingsStore.TryLoad(_path);
        foreach (var t in onDisk is null ? [_s] : new[] { _s, onDisk })
        {
            t.Hotkey = _hotkey.Value;
            t.CancelHotkey = _cancel.Value;
            t.Microphone = SelectedMic(_mic);
            if (_moved.Contains(_silence)) t.SilenceTimeoutMs = (int)Math.Round(_silence.Value * 1000);
            if (_moved.Contains(_noSpeech)) t.NoSpeechTimeoutMs = (int)Math.Round(_noSpeech.Value * 1000);
            if (_moved.Contains(_maxLength)) t.MaxRecordingMs = (int)Math.Round(_maxLength.Value * 1000);
            t.Sounds = _sounds.Checked;
            t.FixGameTerms = _fixTerms.Checked;
            t.AutoUpdate = _autoUpdate.Checked;
            t.OverlayPosition = OverlayPositions[_overlay.SelectedIndex].Value;
            t.OverlayStyle = OverlayStyles[_overlayStyle.SelectedIndex].Value;
            t.DiscordMode = _discord.ModeValue;
            t.DiscordKey = _discord.Key.Value ?? t.DiscordKey;
            t.WowPath = _wow.Value;
            if (_engine.Changed) t.Engine = _engine.Value;
            if (_languageChanged) t.Language = _languageCodes[_language.SelectedIndex];
        }
        try
        {
            SettingsStore.Save(_path, onDisk ?? _s);
            _host?.Apply(); // hotkeys back on, a new engine loads, the overlay moves
            ShowSaved();
        }
        catch (Exception ex)
        {
            Log.Error("Couldn't save the settings", ex);
            _saveState.Text = "Couldn't save: " + ex.Message;
            _saveState.ForeColor = _t.Bad;
        }
    }

    void ShowSaved()
    {
        _saveState.Text = "✓ Saved";
        _saveState.ForeColor = _t.Good;
        _savedTimer.Stop();
        _savedTimer.Start();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (_saveTimer.Enabled) SaveNow();
        base.OnFormClosing(e);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        StopPreview();
        if (_host is not null)
        {
            _host.StatusChanged -= OnStatusChanged;
            _host.UpdateChanged -= OnUpdateChanged;
        }
        _saveTimer.Dispose();
        _savedTimer.Dispose();
        base.OnFormClosed(e);
    }

    // ================================================================ what each page shows

    void RefreshAll()
    {
        RefreshTiming();
        RefreshDiscord();
        RefreshGame();
        RefreshSpeech();
        RefreshUpdate();
        RefreshHome();
    }

    void RefreshUpdate()
    {
        var status = _host?.Update ?? new UpdateStatus(UpdateStage.NotInstalled);
        _updateButton.Text = status.Stage == UpdateStage.Ready ? "Install" : "Check now";
        _updateButton.Enabled = !status.Busy && status.Stage != UpdateStage.NotInstalled;
        _updateRow.SetSub(status.Describe(_autoUpdate.Checked), status.Stage switch
        {
            UpdateStage.Ready or UpdateStage.UpToDate => _t.Good,
            UpdateStage.Offline or UpdateStage.Failed => _t.Bad,
            _ => null,
        });
    }

    void UpdateClicked()
    {
        if (_host is null) return;
        if (_host.Update.Stage != UpdateStage.Ready) _host.CheckForUpdate();
        else if (!_host.InstallUpdate()) Warn(_updateRow, "Finish your message first: installing restarts Yap-o-Matic.");
    }

    void RefreshTiming()
    {
        _silenceRow.SetSub($"Once you've been quiet this long, it stops listening and types what you said, or shows it to check first if that's on. " +
            $"Longer lets you stop and think mid-sentence; shorter is quicker. Default {Seconds(new DictationSettings().SilenceTimeoutMs / 1000.0)}.");
        _noSpeechRow.SetSub($"If you press the talk key and say nothing, it gives up after this. Default {Seconds(new DictationSettings().NoSpeechTimeoutMs / 1000.0)}.");
        _maxLengthRow.SetSub($"A message is sent when it gets this long, even mid-word. Default {Seconds(new DictationSettings().MaxRecordingMs / 1000.0)}.");
    }

    static string Seconds(double v) => v == 1 ? "1 second" : $"{v:0.#} seconds";

    void RefreshDiscord()
    {
        _discordSteps.Visible = _discordOn.Checked;
        var key = _discord.Key.Value ?? "the key";
        _bindStep.Title.Text = "In Discord, add a Push to Mute keybind";
        _bindStep.SetSub($"Settings > System > Custom Keybinds > Add a Keybind > Push to Mute. Click its key box, then click the button here: it presses {key} for you.");
        if (!_pressing) _press.Text = $"Press {key} in 3 s";
        _bindStep.PerformLayout();
    }

    void RefreshGame()
    {
        var install = _wow.Install;
        var badge = (Badge)_wowRow.LeftPart!;
        if (install is null)
        {
            badge.Set(Tone.Bad, Glyph.Cross);
            _wowRow.Title.Text = "WoW: Forever wasn't found";
            _wowRow.SetSub(_wow.Value is null
                ? "Pick its folder below with Browse (the World of Warcraft folder or its _forever_ folder). Until then, messages are only copied to the clipboard."
                : "It isn't in that folder. Pick the World of Warcraft folder or its _forever_ folder, or clear the box to find it by itself.", _t.Bad);
        }
        else
        {
            badge.Set(Tone.Good, Glyph.Check);
            _wowRow.Title.Text = "WoW: Forever found";
            _wowRow.SetSub($"{install.ExePath}, version {install.Version ?? "?"}");
        }
        _addonRow.SetSub(_wow.AddonState.Text + (_wow.AddonButton.Enabled ? " Type /reload in WoW after reinstalling." : ""));
    }

    void RefreshSpeech()
    {
        foreach (var (value, dot) in _engineChoices) dot.On = value == _engine.Value;
    }

    void RefreshHome()
    {
        // The header: what it's doing, how to talk, and a pill to see it at a glance
        var state = _host?.State ?? DictationState.Idle;
        var (tone, pill, title) = state switch
        {
            DictationState.Loading => (Tone.Neutral, "Getting ready", "Getting ready"),
            DictationState.Listening => (Tone.Bad, "Listening", "Listening…"),
            DictationState.Transcribing => (Tone.Busy, "Working", "Working out what you said"),
            DictationState.Error => (Tone.Bad, "Needs a look", "Something's wrong"),
            _ => (Tone.Good, "Ready", "Ready when you are!"),
        };
        _pill.Set(tone, pill);
        _barState.Text = pill;
        _statusTitle.Text = title;
        _statusLine.SuspendLayout();
        foreach (Control c in _statusLine.Controls.Cast<Control>().ToList()) c.Dispose();
        if (state == DictationState.Idle)
        {
            _statusLine.Controls.Add(LineText("In WoW, press"));
            var caps = new KeyCaps(_t) { Keys = _hotkey.Value, Margin = new Padding(S(6), 0, S(6), 0) };
            _statusLine.Controls.Add(caps);
            _statusLine.Controls.Add(LineText("and say what you want to type."));
        }
        else
        {
            _statusLine.Controls.Add(LineText(state switch
            {
                DictationState.Loading => "Loading the speech engine. It takes a few seconds.",
                DictationState.Listening => "It stops when you pause.",
                DictationState.Transcribing => "Your message goes to chat in a moment.",
                _ => _host?.StartupError ?? _host?.StatusLine ?? "",
            }));
        }
        _statusLine.ResumeLayout();

        // The checklist
        var micName = SelectedMic(_mic);
        var micOk = micName is null || MicRecorder.FindDevice(micName) >= 0;
        _homeMic.Set(micOk ? Tone.Good : Tone.Bad, micOk ? micName ?? "Windows default microphone" : $"{micName} isn't plugged in");
        var install = _wow.Install;
        var addonOk = _wow.AddonState.Text.StartsWith("Installed and up to date");
        _homeWow.Set(install is null ? Tone.Bad : Tone.Good, install is null
            ? "Not found. Messages are only copied to the clipboard until it is."
            : addonOk ? "Found, and the addon is up to date" : "Found. " + _wow.AddonState.Text);
        _homeDiscord.Set(_discordOn.Checked ? Tone.Good : Tone.Neutral, _discordOn.Checked
            ? $"Mutes you while you talk ({_discord.Key.Value})"
            : "Doesn't mute you: your voice channel hears you talk to the game");
        var parakeet = SpeechEngines.IsParakeet(_engine.Value);
        _homeEngine.Set(Tone.Good, parakeet ? "Parakeet, on the processor" : "Whisper, on your graphics card");
        _barEngine.Text = parakeet ? "Parakeet (processor)" : "Whisper (graphics card)";
        _checks.Title = micOk && install is not null ? "Everything's hooked up" : "Needs a look";

        // Recent messages
        _recent.Rows = [.. (_host?.Recent ?? []).Take(6)];
    }

    Label LineText(string text) =>
        new() { Text = text, AutoSize = true, Font = _t.Body, ForeColor = _t.SubText, Margin = new Padding(0, S(5), 0, 0), UseMnemonic = false, MaximumSize = new Size(_pageWidth - S(220), 0) };

    // ================================================================ microphone test and Discord key

    void StartPreview()
    {
        StopPreview();
        try
        {
            var rec = _preview = new MicRecorder();
            rec.Frame += frame =>
            {
                double sum = 0;
                foreach (var x in frame) sum += x * x;
                var rms = Math.Sqrt(sum / frame.Length);
                // Same log scale as the overlay: about -60 dB..0 dB → 0..100.
                var v = (int)Math.Clamp((20 * Math.Log10(rms + 1e-9) + 60) * 100 / 60, 0, 100);
                if (IsHandleCreated) BeginInvoke(() => _level.Value = v);
            };
            rec.Start(MicRecorder.FindDevice(SelectedMic(_mic)));
            _test.Text = "Stop";
        }
        catch (Exception ex)
        {
            Log.Error("Mic preview failed", ex);
            StopPreview();
            MessageBox.Show(this, "Couldn't open that microphone: " + ex.Message, Text);
        }
    }

    void StopPreview()
    {
        _preview?.Dispose();
        _preview = null;
        _level.Value = 0;
        _test.Text = "Test";
    }

    bool _pressing;

    async Task PressDiscordKey()
    {
        if (_pressing || _discord.Key.Value is not { } key) return;
        _pressing = true;
        try
        {
            for (var i = 3; i > 0; i--) { _press.Text = $"Pressing {key} in {i}…"; await Task.Delay(1000); }
            var d = new DiscordMute();
            d.Configure(new DictationSettings { DiscordMode = "Off", DiscordKey = key });
            d.TapForBinding();
            _press.Text = $"Pressed {key}";
            await Task.Delay(1500);
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Discord key"); }
        finally
        {
            _pressing = false;
            if (!IsDisposed) RefreshDiscord();
        }
    }
}
