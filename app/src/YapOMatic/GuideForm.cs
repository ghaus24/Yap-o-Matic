using YapOMatic.Core;
using static YapOMatic.Ui;

namespace YapOMatic;

/// <summary>What the guide needs from the running app.</summary>
interface IGuideHost
{
    /// <summary>Null until the speech model has loaded.</summary>
    DictationController? Controller { get; }
    string? Backend { get; }
    string? StartupError { get; }
    /// <summary>Raised once the model has loaded, or failed to.</summary>
    event Action? ModelReady;
    /// <summary>Hotkeys off, so pressing them in the hotkey box records them instead of dictating.</summary>
    void PauseHotkeys();
    /// <summary>Re-reads the settings file and applies it (hotkeys back on).</summary>
    void Apply();
}

/// <summary>
/// First-run walkthrough: mic and talk key (with a test dictation that isn't sent), WoW and the addon,
/// Discord, a real message in WoW, then Start with Windows. Each page's choices are saved and applied
/// when you move on, so the next page tests the real settings. It looks like the main window: a header
/// instead of a title bar, the steps in a strip, group boxes and the same controls.
/// </summary>
sealed class GuideForm : HeaderlessForm
{
    readonly string _path;
    readonly IGuideHost? _host;
    readonly DictationSettings _s;
    readonly List<(string Title, Stack Page)> _pages = [];
    readonly int _pageWidth = S(640);
    static int Pad => S(24);

    // Frame
    readonly Panel _header, _content, _bottom;
    readonly Label _title = new() { AutoSize = true, UseMnemonic = false };
    readonly Label _subtitle = new() { AutoSize = true, UseMnemonic = false };
    readonly StepStrip _steps;
    readonly Button _next = new() { Text = "Next", AutoSize = true };
    readonly Button _back = new() { Text = "Back", AutoSize = true };
    readonly Button _skip = new() { Text = "Skip the guide", AutoSize = true };
    int _index;

    // Page 2: microphone and talk key
    readonly ComboBox _mic = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = S(280) };
    readonly LevelMeter _level;
    readonly HotkeyEditor _hotkey;
    readonly Label _testPrompt, _testResult;
    MicRecorder? _preview;

    // Pages 3 and 4
    readonly WowPicker _wow;
    readonly DiscordPicker _discord;
    readonly Row _wowRow, _addonRow;
    readonly ToggleSwitch _discordOn;
    Card _discordSetup = null!;
    readonly Row _recordStep;

    // Page 5: a real message in WoW
    readonly Label _tryPrompt, _tryResult;

    // Page 6
    readonly ToggleSwitch _startup;

    const int MicPage = 1, WowPage = 2, TryPage = 4;

    public GuideForm(string? path = null, IGuideHost? host = null)
    {
        _path = path ?? SettingsStore.DefaultPath;
        _host = host;
        // A file with a typo: the app runs on defaults, and so does the guide (saving keeps a copy of the file).
        _s = SettingsStore.TryLoad(_path) ?? new DictationSettings();
        _wow = new WowPicker(_s.WowPath, _s.WowProductCode);
        _discord = new DiscordPicker(_s.DiscordMode, _s.DiscordKey, discordPath: false);

        Text = "Yap-o-Matic setup guide";
        Icon = AppIcons.App(); // for the taskbar and Alt+Tab
        ShowIcon = false;      // no title bar: the header is the top of the window
        Font = _t.Body;
        BackColor = _t.Window;
        ForeColor = _t.Text;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ShowInTaskbar = true;

        // ---- frame: header (goblin and sign, title, which step), the steps, the page, Back and Next
        _header = new Panel { Dock = DockStyle.Top, BackColor = _t.Panel };
        var art = new ArtBox(AppIcons.Combo()) { BackColor = _t.Panel };
        art.Size = new Size((int)Math.Round(S(80) / art.Aspect), S(80));
        _title.Font = _t.Title;
        _title.ForeColor = _t.Text;
        _title.Text = "Setup guide";
        _subtitle.ForeColor = _t.SubText;
        _header.Controls.AddRange([art, _title, _subtitle]);
        _header.Height = art.Height + 2 * S(10);
        void PlaceHeader()
        {
            art.Location = new Point(Pad, (_header.Height - art.Height) / 2);
            var textH = _title.Height + S(4) + _subtitle.Height;
            _title.Location = new Point(art.Right + S(20), (_header.Height - textH) / 2);
            _subtitle.Location = new Point(_title.Left + S(2), _title.Bottom + S(4));
        }
        _header.Resize += (_, _) => PlaceHeader();
        _subtitle.SizeChanged += (_, _) => PlaceHeader();
        _header.Paint += (_, e) => { using var pen = new Pen(_t.Border); e.Graphics.DrawLine(pen, 0, _header.Height - 1, _header.Width, _header.Height - 1); };
        UseAsTitleBar(_header, minimize: false);

        _steps = new StepStrip(_t, ["Welcome", "Microphone", "WoW", "Discord", "Try it", "Done"]) { Dock = DockStyle.Top, BackColor = _t.Window };
        var stepsPad = new Panel { Dock = DockStyle.Top, Height = _steps.Height + S(12), BackColor = _t.Window, Padding = new Padding(Pad, S(12), Pad, 0) };
        stepsPad.Controls.Add(_steps);

        _content = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = _t.Window };

        _bottom = new Panel { Dock = DockStyle.Bottom, Height = S(60), BackColor = _t.StatusBar };
        _bottom.Controls.AddRange([_skip, _back, _next]);
        void PlaceBottom()
        {
            var y = (_bottom.Height - _next.Height) / 2;
            _next.Location = new Point(_bottom.ClientSize.Width - Pad - _next.Width, y);
            _back.Location = new Point(_next.Left - S(10) - _back.Width, y);
            _skip.Location = new Point(Pad, y);
        }
        _bottom.Resize += (_, _) => PlaceBottom();
        foreach (var b in new[] { _next, _back, _skip }) b.SizeChanged += (_, _) => PlaceBottom();
        _bottom.Paint += (_, e) => { using var pen = new Pen(_t.Border); e.Graphics.DrawLine(pen, 0, 0, _bottom.Width, 0); };

        Controls.Add(_content);
        Controls.Add(stepsPad);
        Controls.Add(_header);
        Controls.Add(_bottom);

        // ---- controls the pages use
        _level = new LevelMeter(_t) { Width = S(200) };
        _hotkey = new HotkeyEditor(_t, allowNone: false);
        _testPrompt = Para("");
        _testResult = Para("");
        _tryPrompt = Para("");
        _tryResult = Para("");
        _wowRow = new Row(_t, "WoW: Forever", "", left: new Badge(_t, S(28)));
        _addonRow = new Row(_t, "Yap-o-Matic addon", "", glyph: Glyph.Puzzle, right: _wow.AddonButton);
        _discordOn = new ToggleSwitch(_t, on: _discord.ModeValue != "Off");
        _startup = new ToggleSwitch(_t, on: StartWithWindows.Enabled);
        _discord.Key.Width = S(90);
        _discord.Key.Font = _t.Body;
        _recordStep = new Row(_t, "Record it in Discord", "", left: new Badge(_t, S(28)).SetNumber(Tone.Accent, 3), right: _discord.Press);

        // ---- pages
        AddPage("Welcome", p =>
        {
            Box(p, "Welcome").Add(
                Para("Yap-o-Matic types what you say into World of Warcraft: Forever chat. This takes a couple of minutes:"),
                Step(1, "Check your microphone and pick your talk key, with a test"),
                Step(2, "Find WoW and install the addon"),
                Step(3, "Mute you in Discord while you talk (if you want)"),
                Step(4, "Send a first message in WoW"),
                Note("You can skip any step, and open this guide again later: right-click the goblin in the system tray " +
                     "(bottom right of the screen, maybe under the ^ arrow) and choose \"Setup guide…\"."));
        });
        AddPage("Microphone and talk key", p =>
        {
            Box(p, "Microphone").Add(
                new Row(_t, "Microphone", null, glyph: Glyph.Mic, right: _mic),
                new Row(_t, "Level", "The bar should move when you talk.", glyph: Glyph.Volume, right: _level));
            Box(p, "Talk key").Add(
                new Row(_t, "Talk key", "Press it in WoW and talk. Click Change, then press the keys you want, e.g. Ctrl+Shift+D.", glyph: Glyph.Keyboard, right: _hotkey));
            Box(p, "Test it here").Add(_testPrompt, _testResult);
        });
        AddPage("WoW: Forever", p =>
        {
            var folder = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = Padding.Empty };
            _wow.Path.Width = S(200);
            _wow.Path.Margin = new Padding(0, S(4), S(8), 0);
            _wow.Browse.Margin = Padding.Empty;
            folder.Controls.AddRange([_wow.Path, _wow.Browse]);
            Box(p, "WoW: Forever").Add(
                _wowRow,
                new Row(_t, "Other folder", "Only if WoW wasn't found, or the wrong copy was. Leave it empty otherwise.", glyph: Glyph.Folder, right: folder),
                _addonRow);
        });
        AddPage("Discord", p =>
        {
            Box(p, "While you talk").Add(
                new Row(_t, "Mute me in Discord while I talk", "So your friends don't hear you talking to the game. You're unmuted as soon as the message is done.",
                    glyph: Glyph.Headset, right: _discordOn));
            var keyRow = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = Padding.Empty };
            _discord.Key.Margin = new Padding(0, S(4), S(8), 0);
            _discord.CaptureButton.Margin = Padding.Empty;
            keyRow.Controls.AddRange([_discord.Key, _discord.CaptureButton]);
            _discordSetup = Box(p, "Set it up in Discord, once");
            _discordSetup.Add(
                new Row(_t, "The key Yap-o-Matic presses for you", "F13 to F24 aren't on any keyboard, so they never clash with yours. Change it only if you already use it.",
                    left: new Badge(_t, S(28)).SetNumber(Tone.Accent, 1), right: keyRow),
                new Row(_t, "In Discord, add a Push to Mute keybind", "Click the gear next to your name (bottom left), then System > Custom Keybinds > Add a Keybind, and pick Push to Mute.",
                    left: new Badge(_t, S(28)).SetNumber(Tone.Accent, 2)),
                _recordStep);
        });
        AddPage("Try it in WoW", p =>
        {
            Box(p, "Send a first message").Add(_tryPrompt, _tryResult,
                Note("Start a message with where it should go: \"Guild, …\", \"Party, …\", \"Whisper Arthas Menethil, …\", with a short pause after it."));
        });
        AddPage("All set", p =>
        {
            Box(p, "All set").Add(
                Para("That's it. Press your talk key in game whenever you want to talk instead of type."),
                new Row(_t, "Start Yap-o-Matic when I sign in to Windows", "So it's always ready when you play.", glyph: Glyph.Power, right: _startup));
            Box(p, "Quick guide").Add(
                Item("1.", "Press your talk key. A beep means it's listening."),
                Item("2.", "Say where it goes, pause briefly, then say your message: \"Guild, what time is the raid tonight?\", " +
                           "\"Party, watch out for the pat.\" or \"Whisper John Smith, it's a trap!\""),
                Item("3.", "Stop talking and it finishes by itself, or press your talk key again to finish straight away."),
                Item("4.", "Your message is sent right away. To check each one before it goes, turn on Confirm before sending " +
                           "in game: Options > AddOns > Yap-o-Matic. Then press your talk key to send it, or twice to drop it."),
                Heading("Tips"),
                Item("•", "End a message with \"cancel\", \"never mind\" or \"scratch that\" to throw it away: " +
                          "\"Guild, wait, never mind\" sends nothing."),
                Item("•", "By default every message must start with a channel word, which makes channels much more reliable. " +
                          "To send messages without one to your last chat instead, change Channel fallback in the same options."),
                Item("•", "Start with \"slash\" for emotes and other slash commands: \"Slash sit\" does /sit, and " +
                          "\"Slash dance\" does /dance."));
        });

        // Every button, including the shared pickers', in the window's style; Next in green.
        ButtonSkin.ApplyAll(this, _t);
        foreach (var (_, page) in _pages) ButtonSkin.ApplyAll(page, _t);
        ButtonSkin.Apply(_next, _t, primary: true);

        _skip.Click += (_, _) => Close();
        _next.Click += (_, _) => { if (_index == _pages.Count - 1) Close(); else ShowPage(_index + 1); };
        _back.Click += (_, _) => ShowPage(_index - 1);
        AcceptButton = _next;

        FillMics(_mic, _s.Microphone);
        _mic.SelectedIndexChanged += (_, _) => { if (_index == MicPage) StartPreview(); };
        _hotkey.Value = _s.Hotkey;
        // Hotkeys are off while a key is being picked, and back on (with the new key saved) when that ends,
        // also when it ends by switching to WoW.
        _hotkey.CaptureStarted += () => _host?.PauseHotkeys();
        _hotkey.CaptureEnded += () => { SaveAndApply(); ShowTestPrompt(); };
        _discordOn.CheckedChanged += () => { _discord.Mode.SelectedIndex = _discordOn.Checked ? 0 : 1; ShowDiscordSteps(); };
        _discord.Key.TextChanged += (_, _) => ShowDiscordSteps();
        _wow.Found.TextChanged += (_, _) => ShowWow();
        _wow.AddonState.TextChanged += (_, _) => ShowWow();
        ShowDiscordSteps();
        ShowWow();

        if (_host != null)
        {
            _host.ModelReady += OnModelReady;
            if (_host.Controller != null) Hook(_host.Controller);
        }
        ShowPage(0, save: false);
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        // Sized for the biggest page, so the window doesn't jump between pages, but no bigger than the screen.
        var tallest = 0;
        foreach (var (_, page) in _pages)
        {
            _content.Controls.Clear();
            _content.Controls.Add(page);
            page.PerformLayout();
            tallest = Math.Max(tallest, page.Height);
        }
        _content.Controls.Clear();
        _content.Controls.Add(_pages[_index].Page);
        var work = Screen.FromPoint(Cursor.Position).WorkingArea;
        var chrome = _header.Height + _steps.Height + S(12) + _bottom.Height;
        var h = Math.Min(chrome + tallest + 2 * S(16), work.Height - Frame.Height - S(40));
        Size = new Size(2 * Pad + _pageWidth + SystemInformation.VerticalScrollBarWidth, h) + Frame;
        Location = new Point(work.Left + (work.Width - Width) / 2, work.Top + (work.Height - Height) / 2);
    }

    void ShowPage(int index, bool save = true)
    {
        if (save) SaveAndApply();
        _index = index;
        _content.SuspendLayout();
        _content.Controls.Clear();
        var page = _pages[index].Page;
        page.Location = new Point(Pad, S(16));
        _content.Controls.Add(page);
        _content.AutoScrollPosition = Point.Empty;
        _content.ResumeLayout();
        _steps.Current = index;
        _subtitle.Text = $"Step {index + 1} of {_pages.Count}: {_pages[index].Title}";
        _back.Enabled = index > 0;
        _next.Text = index == _pages.Count - 1 ? "Finish" : "Next";
        _skip.Visible = index < _pages.Count - 1;
        ActiveControl = _next; // not the key picker: that would start recording keys at once

        if (index == MicPage) { StartPreview(); ShowTestPrompt(); } else StopPreview();
        if (_host?.Controller is { } c) c.Rehearsal = index == MicPage;
        // The app installs the addon on its own once it has started, maybe after this window opened.
        if (index == WowPage) { _wow.Refresh(); ShowWow(); }
        if (index == TryPage) ShowTryPrompt();
    }

    /// <summary>Saves what the guide edits and has the app use it at once.</summary>
    void SaveAndApply()
    {
        // Onto the file as it is now, like the settings window: the overlay can be moved from the tray
        // meanwhile, or the file edited by hand.
        var onDisk = SettingsStore.TryLoad(_path);
        foreach (var t in onDisk is null ? [_s] : new[] { _s, onDisk })
        {
            t.Microphone = SelectedMic(_mic);
            if (_hotkey.Value != null) t.Hotkey = _hotkey.Value;
            t.WowPath = _wow.Value;
            t.DiscordMode = _discord.ModeValue;
            t.DiscordKey = _discord.Key.Value ?? t.DiscordKey;
        }
        SettingsStore.Save(_path, onDisk ?? _s);
        _host?.Apply();
    }

    void ShowWow()
    {
        var found = _wow.Install is not null;
        ((Badge)_wowRow.LeftPart!).Set(found ? Tone.Good : Tone.Bad, found ? Glyph.Check : Glyph.Cross);
        _wowRow.Title.Text = found ? "WoW: Forever found" : "WoW: Forever wasn't found";
        _wowRow.SetSub(_wow.Found.Text.TrimStart('✓', ' '), found ? null : _t.Bad);
        _addonRow.SetSub(_wow.AddonState.Text + " The addon sends each message to the right chat channel. If WoW is running, type /reload in chat after installing it.");
    }

    void ShowDiscordSteps()
    {
        _discordSetup.Visible = _discordOn.Checked;
        var key = _discord.Key.Value ?? "the key";
        _recordStep.SetSub($"Click \"Press it in 3 s\" here, then within 3 seconds click Record Keybind in Discord and leave the keyboard alone. " +
                           $"Yap-o-Matic presses {key} for you; click Stop Recording if Discord is still recording.");
    }

    // ---- live test

    void OnModelReady()
    {
        if (_host?.Controller is { } c) { Hook(c); c.Rehearsal = _index == MicPage; }
        ShowTestPrompt();
        _wow.Refresh(); // the app has just installed or updated the addon, if it needed to
        ShowWow();
    }

    void Hook(DictationController c)
    {
        c.StateChanged += OnState;
        c.Transcribed += OnTranscribed;
        c.Sent += OnSent;
        c.Notice += OnNotice;
    }

    void Unhook(DictationController c)
    {
        c.StateChanged -= OnState;
        c.Transcribed -= OnTranscribed;
        c.Sent -= OnSent;
        c.Notice -= OnNotice;
        c.Rehearsal = false;
    }

    void ShowTestPrompt()
    {
        Result(_testResult, "", _t.Text);
        if (_host is null) { _testPrompt.Text = $"Press {_s.Hotkey} and say \"testing one two three\"."; return; }
        if (_host.StartupError is { } err) { _testPrompt.Text = "The speech model couldn't load: " + err; return; }
        _testPrompt.Text = _host.Controller is null
            ? "Loading the speech model… (the first start can take a minute)"
            : $"Press {_s.Hotkey}, say \"testing one two three\", then stop talking. Nothing is sent to WoW on this page.";
    }

    void ShowTryPrompt()
    {
        Result(_tryResult, "", _t.Text);
        _tryPrompt.Text = _wow.Install is null
            ? "WoW: Forever wasn't found (step 3), so this can't be tried yet. You can finish and set the folder later in the main window."
            : $"Switch to WoW, log in to a character, press {_s.Hotkey} and say \"say hello everyone\". " +
              "\"Hello everyone\" appears in Say chat. If nothing shows up in game, come back here: this page says what went wrong.";
    }

    void OnState(DictationState s)
    {
        var target = _index == MicPage ? _testResult : _index == TryPage ? _tryResult : null;
        if (target is null) return;
        if (s == DictationState.Listening) Result(target, "Listening… it stops after a short pause.", _t.Text);
        else if (s == DictationState.Transcribing) Result(target, "Working out what you said…", _t.Text);
    }

    void OnTranscribed(string text)
    {
        if (_index != MicPage) return;
        var where = _host?.Backend == "Cuda" ? "on your NVIDIA graphics card" : "on the processor, so each message takes a few seconds";
        Result(_testResult, $"✓ Heard: \"{text}\"\nSpeech recognition runs {where}. If the words are wrong, check the microphone above.", _t.Good);
    }

    void OnSent(string text)
    {
        if (_index == TryPage) Result(_tryResult, $"✓ Sent to WoW: \"{text}\". You're ready.", _t.Good);
    }

    void OnNotice(string message)
    {
        if (_index == MicPage) Result(_testResult, message, _t.Bad);
        else if (_index == TryPage) Result(_tryResult, message, _t.Bad);
    }

    static void Result(Label l, string text, Color color) { l.Text = text; l.ForeColor = color; l.Visible = text.Length > 0; }

    // ---- mic level preview (its own capture, separate from dictation)

    void StartPreview()
    {
        StopPreview();
        try
        {
            var device = MicRecorder.FindDevice(SelectedMic(_mic));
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
            rec.Start(device);
        }
        catch (Exception ex)
        {
            Log.Error("Mic preview failed", ex);
            Result(_testResult, "Couldn't open that microphone: " + ex.Message, _t.Bad);
        }
    }

    void StopPreview()
    {
        _preview?.Dispose();
        _preview = null;
        _level.Value = 0;
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        StopPreview();
        SaveAndApply();
        try { if (StartWithWindows.Enabled != _startup.Checked) StartWithWindows.Enabled = _startup.Checked; }
        catch (Exception ex) { Log.Error("Couldn't change Start with Windows", ex); }
        if (_host != null)
        {
            _host.ModelReady -= OnModelReady;
            if (_host.Controller is { } c) Unhook(c);
        }
        base.OnFormClosed(e);
    }

    // ---- layout

    void AddPage(string title, Action<Stack> build)
    {
        var page = new Stack(_pageWidth) { BackColor = _t.Window, ForeColor = _t.Text, Padding = new Padding(0, 0, 0, S(4)) };
        build(page);
        _pages.Add((title, page));
    }

    /// <summary>A group box on the page, with its title in the top edge.</summary>
    Card Box(Stack page, string title)
    {
        var card = new Card(_t, _pageWidth, title) { BackColor = _t.Window };
        page.Controls.Add(card);
        return card;
    }

    Label Para(string text) =>
        new() { Text = text, AutoSize = true, Font = _t.Body, ForeColor = _t.Text, UseMnemonic = false, Margin = new Padding(S(16), S(4), S(16), S(6)) };

    Label Note(string text) =>
        new() { Text = text, AutoSize = true, Font = _t.Small, ForeColor = _t.SubText, UseMnemonic = false, Margin = new Padding(S(16), S(6), S(16), S(6)) };

    Label Heading(string text) =>
        new() { Text = text, AutoSize = true, Font = _t.Strong, ForeColor = _t.Text, UseMnemonic = false, Margin = new Padding(S(16), S(10), S(16), S(2)) };

    /// <summary>A numbered or bulleted line, its text wrapping clear of the number.</summary>
    ListItem Item(string mark, string text) => new(mark, text, _t.Body, _t.Text, S(22)) { Margin = new Padding(S(16), S(3), S(16), S(3)) };

    Row Step(int n, string text) => new(_t, text, null, left: new Badge(_t, S(28)).SetNumber(Tone.Accent, n));
}
