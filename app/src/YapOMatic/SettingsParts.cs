using YapOMatic.Core;

namespace YapOMatic;

/// <summary>Layout and scaling helpers shared by the settings window and the setup guide.</summary>
static class Ui
{
    /// <summary>Display scale (1 = 100%). Fonts follow Windows' scale by themselves; fixed widths don't.</summary>
    internal static float Scale = GetDpiForSystem() / 96f;
    internal static int S(int px) => (int)Math.Round(px * Scale);
    internal static float S(float px) => px * Scale;

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern uint GetDpiForSystem();

    // The windows are always dark (Program sets it), so these are colours that read on a dark window.
    /// <summary>Text colour for "this worked".</summary>
    internal static Color Good => Color.FromArgb(110, 200, 120);
    /// <summary>Text colour for problems: a readable salmon.</summary>
    internal static Color Bad => Color.FromArgb(255, 120, 110);

    /// <summary>WinForms' dark mode leaves links dark blue, which can't be read on a dark window.</summary>
    internal static T Readable<T>(T link) where T : LinkLabel
    {
        (link.LinkColor, link.ActiveLinkColor, link.VisitedLinkColor) =
            (Color.FromArgb(110, 170, 255), Color.FromArgb(160, 200, 255), Color.FromArgb(180, 150, 255));
        return link;
    }

    /// <summary>
    /// Colours a window's title bar, which Windows draws: dark caption buttons on Windows 10 and 11, and on
    /// Windows 11 also the caption, its text and the window's border in the given colours. Windows that can't
    /// do it (older builds) leave it as it was.
    /// </summary>
    internal static void TitleBar(IntPtr window, Color caption, Color text, Color border)
    {
        static int Ref(Color c) => c.R | c.G << 8 | c.B << 16; // COLORREF: 0x00BBGGRR
        int on = 1;
        DwmSetWindowAttribute(window, 20, ref on, sizeof(int)); // DWMWA_USE_IMMERSIVE_DARK_MODE
        foreach (var (attr, colour) in new[] { (34, border), (35, caption), (36, text) }) // BORDER, CAPTION, TEXT_COLOR
        {
            var v = Ref(colour);
            DwmSetWindowAttribute(window, attr, ref v, sizeof(int));
        }
    }

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    public const string DefaultMic = "Windows default microphone";

    public static void FillMics(ComboBox box, string? current)
    {
        box.Items.Clear();
        box.Items.Add(DefaultMic);
        foreach (var name in MicRecorder.DeviceNames()) box.Items.Add(name);
        var found = MicRecorder.FindDevice(current);
        if (string.IsNullOrWhiteSpace(current)) box.SelectedIndex = 0;
        else if (found >= 0) box.SelectedIndex = found + 1;
        else box.SelectedIndex = box.Items.Add(current); // not plugged in now: keep it
    }

    public static string? SelectedMic(ComboBox box) => box.SelectedIndex <= 0 ? null : (string)box.SelectedItem!;

    /// <summary>
    /// Sizes the window to its contents, but no bigger than the screen. <paramref name="content"/> sits in an
    /// auto-scrolling panel; <paramref name="bottom"/> is docked below it, always in view.
    /// </summary>
    public static void FitToScreen(Form form, Control content, Control bottom) => FitToScreen(form, content.PreferredSize, bottom);

    public static void FitToScreen(Form form, Size want, Control bottom)
    {
        var work = Screen.FromPoint(Cursor.Position).WorkingArea;
        var frame = form.Size - form.ClientSize;
        var maxH = work.Height - frame.Height - bottom.PreferredSize.Height;
        var scrollbar = want.Height > maxH ? SystemInformation.VerticalScrollBarWidth : 0;
        form.ClientSize = new Size(
            Math.Min(Math.Max(want.Width, bottom.PreferredSize.Width) + scrollbar, work.Width - frame.Width),
            Math.Min(want.Height, maxH) + bottom.PreferredSize.Height);
        form.Location = new Point(work.Left + (work.Width - form.Width) / 2, work.Top + (work.Height - form.Height) / 2);
    }

    public static void Section(TableLayoutPanel g, string title)
    {
        var l = new Label { Text = title, AutoSize = true, Font = new Font(SystemFonts.MessageBoxFont!, FontStyle.Bold), Margin = new Padding(0, g.RowCount == 0 ? 0 : 14, 0, 4) };
        g.Controls.Add(l, 0, g.RowCount);
        g.SetColumnSpan(l, 2);
        g.RowCount++;
    }

    public static void Row(TableLayoutPanel g, string label, Control control, string? help = null)
    {
        g.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Top | AnchorStyles.Left, Margin = new Padding(12, 7, 12, 0) }, 0, g.RowCount);
        if (help is null)
        {
            control.Margin = new Padding(0, 3, 0, 3);
            g.Controls.Add(control, 1, g.RowCount++);
            return;
        }
        var stack = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Margin = new Padding(0, 3, 0, 3) };
        control.Margin = Padding.Empty;
        stack.Controls.Add(control);
        stack.Controls.Add(Help(help));
        g.Controls.Add(stack, 1, g.RowCount++);
    }

    public static Label Help(string text) =>
        new() { Text = text, AutoSize = true, MaximumSize = new Size(S(420), 0), ForeColor = SystemColors.GrayText, Margin = new Padding(0, 2, 0, 0) };

    public static Control Pair(Control a, Control b)
    {
        var p = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        a.Margin = new Padding(0, 1, 6, 0);
        b.Margin = Padding.Empty;
        p.Controls.AddRange([a, b]);
        return p;
    }

    public static Control Stack(Control a, Control b)
    {
        var p = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        a.Margin = Padding.Empty;
        p.Controls.AddRange([a, b]);
        return p;
    }

    public static Button Button(string text, Action onClick)
    {
        var b = new Button { Text = text, AutoSize = true };
        b.Click += (_, _) => onClick();
        return b;
    }
}

/// <summary>Which speech engine runs, and Parakeet's download (it isn't part of the first-run download).</summary>
sealed class EnginePicker
{
    static readonly (string Value, string Text)[] Engines =
    [
        (SpeechEngines.Parakeet, "Parakeet: fast on any PC; for PCs without an NVIDIA GPU"),
        (SpeechEngines.WhisperBeam5, "Whisper: most accurate; fast only with an NVIDIA GPU"),
    ];

    public ComboBox Box { get; } = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = Ui.S(320) };
    public Label State { get; } = new() { AutoSize = true, MaximumSize = new Size(Ui.S(300), 0), Margin = new Padding(0, 5, 8, 0) };
    public Button Download { get; } = new() { Text = "Download", AutoSize = true };
    public string Value
    {
        get => _offered[Math.Max(0, Box.SelectedIndex)].Value;
        set => Box.SelectedIndex = Math.Max(0, Array.FindIndex(_offered, e => e.Value == value));
    }
    /// <summary>The engines offered on this PC, by name.</summary>
    public IEnumerable<string> Values => _offered.Select(e => e.Value);
    /// <summary>
    /// False until another engine is picked, so saving leaves the file's own value (say Whisper, on a PC that can't
    /// run it now). Stays true once picked: switching back must be saved too, the file already has the other one.
    /// </summary>
    public bool Changed { get; private set; }

    readonly (string Value, string Text)[] _offered;
    readonly bool _whisperOffered;

    // shortcut: always downloads to the default folder; a custom ModelsDirectory needs the files copied there.
    readonly string? _modelsDirectory;
    CancellationTokenSource? _cts;

    /// <param name="whisperOffered">Whisper needs an NVIDIA graphics card; without one only Parakeet is listed.</param>
    public EnginePicker(string engine, string? modelsDirectory, bool whisperOffered)
    {
        _modelsDirectory = modelsDirectory;
        _whisperOffered = whisperOffered;
        _offered = whisperOffered ? Engines : [(SpeechEngines.Parakeet, "Parakeet: runs on the processor")];
        foreach (var e in _offered) Box.Items.Add(e.Text);
        Box.SelectedIndex = Math.Max(0, Array.FindIndex(_offered, e => e.Value == SpeechEngines.Choice(engine)));
        Box.SelectedIndexChanged += (_, _) => { Changed = true; Refresh(); };
        Download.Click += async (_, _) => await DownloadAsync();
        Download.HandleDestroyed += (_, _) => _cts?.Cancel(); // window closed mid-download
        Refresh();
    }

    static long Size => Downloads.Parakeet.Sum(i => i.Size);

    void Refresh()
    {
        if (_cts is not null) return; // the download reports its own progress
        var have = ParakeetTranscriber.FindDirectory(_modelsDirectory) is not null;
        (State.Text, State.ForeColor) = (have, Value == SpeechEngines.Parakeet) switch
        {
            (false, _) when !_whisperOffered => ($"Parakeet isn't downloaded yet ({Mb(Size)}).", Ui.Bad),
            (true, _) => ("✓ Parakeet is downloaded.", Ui.Good),
            (false, true) => ($"Parakeet isn't downloaded yet ({Mb(Size)}). Until it is, Whisper runs.", Ui.Bad),
            _ => ($"Parakeet isn't downloaded ({Mb(Size)}).", SystemColors.ControlText),
        };
        Download.Visible = !have;
        Download.Enabled = true;
    }

    async Task DownloadAsync()
    {
        Download.Enabled = false;
        _cts = new CancellationTokenSource();
        using var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("YapOMatic");
        long done = 0;
        try
        {
            foreach (var item in Downloads.Parakeet)
            {
                var before = done;
                var progress = new Progress<long>(n => State.Text = $"Downloading… {Mb(before + n)} of {Mb(Size)}");
                await Downloads.FetchAsync(http, item, Downloads.Root, progress, _cts.Token);
                done += item.Size;
            }
            Log.Info("Downloaded the Parakeet speech model");
            _cts = null;
            Refresh();
        }
        catch (OperationCanceledException) when (_cts?.IsCancellationRequested == true)
        {
            // window closed
        }
        catch (Exception ex)
        {
            Log.Error("Parakeet download failed", ex);
            _cts = null;
            Refresh();
            (State.Text, State.ForeColor) = ("Download failed: " + ex.Message, Ui.Bad);
            Download.Text = "Try again";
        }
    }

    static string Mb(long bytes) => $"{Math.Max(1, bytes >> 20)} MB";
}

/// <summary>WoW: Forever install folder, what was found there, and the addon's state with an install button.</summary>
sealed class WowPicker
{
    public TextBox Path { get; } = new() { Width = Ui.S(320), PlaceholderText = "Find automatically" };
    public Button Browse { get; } = new() { Text = "Browse…", AutoSize = true };
    public Label Found { get; } = new() { AutoSize = true, MaximumSize = new Size(Ui.S(420), 0), ForeColor = SystemColors.GrayText };
    public Label AddonState { get; } = new() { AutoSize = true, MaximumSize = new Size(Ui.S(300), 0), Margin = new Padding(0, 5, 8, 0) };
    public Button AddonButton { get; } = new() { Text = "Install addon", AutoSize = true };
    public WowInstall? Install { get; private set; }
    public string? Value => string.IsNullOrWhiteSpace(Path.Text) ? null : Path.Text.Trim();

    readonly string _productCode;

    public WowPicker(string? wowPath, string productCode)
    {
        _productCode = productCode;
        Path.Text = wowPath ?? "";
        Path.TextChanged += (_, _) => Refresh();
        Browse.Click += (_, _) =>
        {
            using var d = new FolderBrowserDialog { Description = "Pick the World of Warcraft folder (or its _forever_ folder)", UseDescriptionForTitle = true };
            if (d.ShowDialog(Path.FindForm()) == DialogResult.OK) Path.Text = d.SelectedPath;
        };
        AddonButton.Click += (_, _) => InstallAddon();
        Refresh();
    }

    public void Refresh()
    {
        var install = Install = new WowDelivery(new DictationSettings { WowPath = Value, WowProductCode = _productCode }).Install;
        (Found.Text, Found.ForeColor) = (install, Value is null) switch
        {
            (null, true) => ("WoW: Forever wasn't found automatically. Pick its folder with Browse… (the World of Warcraft " +
                             "folder or its _forever_ folder). Until then, dictations are only copied to the clipboard.", Ui.Bad),
            (null, false) => ("WoW: Forever isn't in that folder. Pick the World of Warcraft folder or its _forever_ folder, " +
                              "or clear the box to find it automatically.", Ui.Bad),
            (_, true) => ($"✓ Found automatically: {install.ExePath} (version {install.Version ?? "?"}). " +
                          "You don't need to pick a folder.", Ui.Good),
            _ => ($"✓ Found {install.ExePath} (version {install.Version ?? "?"}).", Ui.Good),
        };
        var bundled = Directory.Exists(TrayApp.BundledAddon);
        var state = install is null || !bundled ? (Core.AddonState?)null : AddonInstaller.State(TrayApp.BundledAddon, install.FlavorDirectory);
        AddonState.Text = state switch
        {
            null when !bundled => "This copy of the app has no addon to install.",
            null => "Find WoW first.",
            Core.AddonState.UpToDate => "Installed and up to date.",
            Core.AddonState.Newer when AddonInstaller.BelowProtocol(install!.FlavorDirectory) =>
                $"Version {AddonInstaller.Version(AddonInstaller.Target(install.FlavorDirectory))} is installed, which this app can't work with. Reinstall it.",
            Core.AddonState.Newer => $"Installed and up to date (version {AddonInstaller.Version(AddonInstaller.Target(install!.FlavorDirectory))}, newer than this app's).",
            Core.AddonState.Outdated => "An older version is installed.",
            Core.AddonState.Linked => "Linked to another folder (a developer setup); left alone.",
            _ => "Not installed.",
        };
        AddonButton.Text = state == Core.AddonState.NotInstalled ? "Install addon" : "Reinstall addon";
        // Not over a newer copy that works: that would downgrade it.
        AddonButton.Enabled = state is Core.AddonState.NotInstalled or Core.AddonState.Outdated or Core.AddonState.UpToDate
            || state == Core.AddonState.Newer && AddonInstaller.BelowProtocol(install!.FlavorDirectory);
    }

    void InstallAddon()
    {
        if (Install is null) return;
        var owner = Path.FindForm();
        try
        {
            AddonInstaller.Install(TrayApp.BundledAddon, Install.FlavorDirectory);
            MessageBox.Show(owner, "Installed. Type /reload in WoW (or restart it) to load it.", owner?.Text);
        }
        catch (Exception ex) { MessageBox.Show(owner, ex.Message, owner?.Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        Refresh();
    }
}

/// <summary>Whether and how to mute Discord, with the key and a button that presses it for Discord's keybind box.</summary>
sealed class DiscordPicker
{
    // What the user gets, then what to set up in Discord (shown under the dropdown).
    // Action = the Discord keybind action to bind the key to (null = not muting).
    static readonly (string Value, string Text, string Help, string? Action)[] Modes =
    [
        ("PushToMute", "Mute me while I dictate (recommended)",
            "Discord can't hear you while you dictate, and you're unmuted as soon as it's done, even if it was " +
            "cancelled or failed. Your own mute button keeps working as usual.", "Push to Mute"),
        ("Off", "Don't mute me",
            "People in your Discord channel will hear you dictate.", null),
    ];

    public const string KeyHelp =
        "The key Yap-o-Matic presses for you. Type its name, e.g. F13 (F13–F24 aren't on any keyboard, so they never " +
        "clash with your keys), or click Capture key and press one. \"Press it in 3 s\" presses it for Discord's keybind recorder.";

    public ComboBox Mode { get; } = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = Ui.S(380) };
    public Label Help { get; } = Ui.Help("");
    public KeyBox Key { get; } = new(requireModifier: false, allowNone: false, keyOnly: true, typeable: true) { Width = Ui.S(120) };
    public Button CaptureButton { get; } = new() { Text = "Capture key", AutoSize = true };
    public Button Press { get; } = new() { Text = "Press it in 3 s", AutoSize = true };
    /// <summary>Key box, Capture key and Press it in 3 s in one row.</summary>
    public Control KeyRow => Ui.Pair(Key, Ui.Pair(CaptureButton, Press));
    public string ModeValue => Modes[Mode.SelectedIndex].Value;
    public string? DiscordAction => Modes[Mode.SelectedIndex].Action;

    /// <param name="discordPath">Add the one-line "In Discord: …" path under the choice (the guide spells it out instead).</param>
    public DiscordPicker(string mode, string key, bool discordPath = true)
    {
        Mode.SelectedIndexChanged += (_, _) =>
        {
            var i = Mode.SelectedIndex;
            Help.Text = i < 0 ? "" : Modes[i].Help + (discordPath && Modes[i].Action is { } a
                ? $"\nIn Discord: Settings > System > Custom Keybinds > Add a Keybind > {a}, with the key below." : "");
            Key.Enabled = CaptureButton.Enabled = i >= 0 && Modes[i].Value != "Off";
        };
        foreach (var m in Modes) Mode.Items.Add(m.Text);
        Mode.SelectedIndex = Math.Max(0, Array.FindIndex(Modes, m => m.Value == mode));
        Key.Value = key;
        CaptureButton.Click += (_, _) => Key.CaptureNextKey();
        Press.Click += async (_, _) =>
        {
            if (Key.Value is not { } k) return;
            try
            {
                await Task.Delay(3000);
                var d = new DiscordMute();
                d.Configure(new DictationSettings { DiscordMode = "Off", DiscordKey = k });
                d.TapForBinding();
            }
            catch (Exception ex) { MessageBox.Show(Press.FindForm(), ex.Message, "Discord key"); }
        };
    }
}

/// <summary>
/// A box that records a key combination when pressed, shown as hotkey text. A typeable box takes a typed
/// key name instead (for keys no keyboard has, like F13) and records a press only after <see cref="CaptureNextKey"/>.
/// </summary>
sealed class KeyBox : TextBox
{
    readonly bool _requireModifier, _allowNone, _keyOnly, _typeable;
    string? _value;
    bool _capturing;

    /// <summary>A key combination was recorded (or cleared with Backspace).</summary>
    public event Action? Captured;

    public KeyBox(bool requireModifier, bool allowNone, bool keyOnly = false, bool typeable = false)
    {
        _requireModifier = requireModifier;
        _allowNone = allowNone;
        _keyOnly = keyOnly;
        _typeable = typeable;
        ReadOnly = !typeable;
        BackColor = SystemColors.Window;
        Width = Ui.S(200);
        ShortcutsEnabled = typeable;
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public string? Value
    {
        get => _value;
        set { _value = string.IsNullOrWhiteSpace(value) ? null : value; Text = _value ?? "(none)"; }
    }

    /// <summary>Records the next key pressed (typeable boxes; the others always record).</summary>
    public void CaptureNextKey()
    {
        _capturing = true;
        Focus();
        Text = "Press a key…";
    }

    bool Recording => !_typeable || _capturing;

    protected override void OnEnter(EventArgs e) { base.OnEnter(e); if (!_typeable) Text = "Press the keys…"; }

    protected override void OnLeave(EventArgs e)
    {
        base.OnLeave(e);
        _capturing = false;
        Text = _value ?? "(none)"; // a typed name that isn't a key goes back to the last good one
    }

    protected override void OnTextChanged(EventArgs e)
    {
        if (_typeable && !_capturing && Focused)
        {
            // Typed: keep it when it's a key name ("F13"), show it in red when it isn't (yet).
            var ok = TryParse(Text, out var display);
            if (ok) _value = display;
            ForeColor = ok ? SystemColors.WindowText : Ui.Bad;
        }
        base.OnTextChanged(e);
    }

    bool TryParse(string text, out string? display)
    {
        display = null;
        try
        {
            var b = HotkeyBinding.Parse(text);
            if (_keyOnly && b.Modifiers != 0) return false;
            if (_requireModifier && b.Modifiers == 0) return false;
            display = b.Display;
            return true;
        }
        catch (FormatException) { return false; }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (!Recording) return base.ProcessCmdKey(ref msg, keyData);
        ForeColor = SystemColors.WindowText;
        if (_typeable && keyData == Keys.Escape) { _capturing = false; Text = _value ?? "(none)"; return true; }

        var key = keyData & Keys.KeyCode;
        var mods = keyData & Keys.Modifiers;
        // Tab moves on, Esc and Enter close the window as usual.
        if (mods == Keys.None && key is Keys.Tab or Keys.Escape or Keys.Enter) return base.ProcessCmdKey(ref msg, keyData);
        if (mods == Keys.Shift && key == Keys.Tab) return base.ProcessCmdKey(ref msg, keyData);

        if (mods == Keys.None && key is Keys.Back or Keys.Delete)
        {
            if (_allowNone) { Value = null; Text = "(none)"; Captured?.Invoke(); }
            return true;
        }
        if (key is Keys.ShiftKey or Keys.ControlKey or Keys.Menu) return true; // wait for the main key

        uint m = 0;
        if (!_keyOnly)
        {
            if (mods.HasFlag(Keys.Control)) m |= HotkeyBinding.ModControl;
            if (mods.HasFlag(Keys.Alt)) m |= HotkeyBinding.ModAlt;
            if (mods.HasFlag(Keys.Shift)) m |= HotkeyBinding.ModShift;
        }
        var text = HotkeyBinding.Format(m, (uint)key);
        if (text is null) { Text = "That key can't be used"; return true; }
        // A bare letter or number would fire while typing in chat.
        var plainKey = key is >= Keys.A and <= Keys.Z or >= Keys.D0 and <= Keys.D9 or Keys.Space;
        if (_requireModifier && m == 0 && plainKey) { Text = "Add Ctrl, Alt or Shift"; return true; }
        _capturing = false;
        Value = text;
        Captured?.Invoke();
        return true;
    }
}
