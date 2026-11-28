using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace YapOMatic;

/// <summary>
/// Small status label over the game: listening (with a mic level bar), transcribing, what was
/// sent, or what went wrong. Click-through, never takes focus, no taskbar button. Shows over WoW
/// in windowed or windowed-fullscreen mode (not exclusive fullscreen, where nothing can).
/// </summary>
sealed class Overlay : Form
{
    static readonly Color Back = Color.FromArgb(20, 20, 24);
    static readonly Color Listening = Color.FromArgb(218, 54, 51);
    static readonly Color Working = Color.FromArgb(227, 179, 65);
    static readonly Color Good = Color.FromArgb(46, 160, 67);
    static readonly Color Bad = Color.FromArgb(218, 54, 51);

    readonly System.Windows.Forms.Timer _hide = new();
    string _text = "";
    Color _dot = Listening;
    bool _showLevel;
    float _level;

    /// <summary>"TopCenter", "BottomCenter", "TopLeft", "TopRight", "BottomLeft", "BottomRight", "Custom" or "Off".</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public string Position { get; set; } = "TopCenter";

    /// <summary>For "Custom": top-left corner as fractions of the screen, "0.4500,0.0400".</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public string? Custom { get; set; }

    bool _moving;
    Point? _grab; // where in the window the mouse grabbed it
    Action<string>? _onMoved;

    public Overlay()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        BackColor = Back;
        Opacity = 0.9;
        DoubleBuffered = true;
        Font = new Font("Segoe UI", 11f, FontStyle.Regular);
        Size = LogicalToDeviceUnits(new Size(420, 40));
        _hide.Tick += (_, _) => { _hide.Stop(); EndMove(); Hide(); };
    }

    /// <summary>
    /// Lets the user drag the label into place. Releasing the mouse calls <paramref name="moved"/>
    /// with the new <see cref="Custom"/> value; right-click (or a minute) cancels.
    /// </summary>
    public void BeginMove(Action<string> moved)
    {
        _onMoved = moved;
        _moving = false;
        var position = Position;
        if (position == "Off") Position = "TopCenter"; // show it somewhere to start from
        Set("Drag me to where the status should appear. Right-click to cancel.", Working, level: false, hideAfterMs: 60000, wrap: true);
        Position = position;
        _moving = true;
        SetClickThrough(false);
        Cursor = Cursors.SizeAll;
    }

    void EndMove()
    {
        if (!_moving) return;
        _moving = false;
        _grab = null;
        Capture = false;
        Cursor = Cursors.Default;
        SetClickThrough(true);
    }

    void SetClickThrough(bool on)
    {
        var ex = GetWindowLong(Handle, -20 /* GWL_EXSTYLE */);
        SetWindowLong(Handle, -20, on ? ex | 0x20 : ex & ~0x20);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (!_moving) return;
        if (e.Button == MouseButtons.Right) { _hide.Stop(); EndMove(); Hide(); return; }
        if (e.Button == MouseButtons.Left) { _grab = e.Location; Capture = true; }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_moving && _grab is { } g)
        {
            var mouse = PointToScreen(e.Location);
            Location = new Point(mouse.X - g.X, mouse.Y - g.Y);
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (!_moving || _grab is null || e.Button != MouseButtons.Left) return;
        var area = Screen.FromControl(this).Bounds;
        var fx = Math.Clamp((Left - area.Left) / (double)area.Width, 0, 1);
        var fy = Math.Clamp((Top - area.Top) / (double)area.Height, 0, 1);
        Custom = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{fx:0.0000},{fy:0.0000}");
        Position = "Custom";
        var moved = _onMoved;
        EndMove();
        moved?.Invoke(Custom);
        Set("Saved. The status will show here.", Good, level: false, hideAfterMs: 1500);
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            // Click-through, never activated, no taskbar/Alt-Tab entry, always on top.
            cp.ExStyle |= 0x20 /* TRANSPARENT */ | 0x80000 /* LAYERED */ | 0x08000000 /* NOACTIVATE */
                          | 0x80 /* TOOLWINDOW */ | 0x8 /* TOPMOST */;
            return cp;
        }
    }

    public void ShowListening() => Set("Listening…", Listening, level: true, hideAfterMs: 0);
    public void ShowTranscribing() => Set("Transcribing…", Working, level: false, hideAfterMs: 0);
    public void ShowSent(string text) => Set(text, Good, level: false, hideAfterMs: 2500);
    // Problems wrap: the advice at the end matters. Sent text is in chat anyway, so one line will do.
    public void ShowProblem(string text) => Set(text, Bad, level: false, hideAfterMs: 6000, wrap: true);

    bool _wrap;
    const TextFormatFlags OneLine = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine;
    const TextFormatFlags Wrapped = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak;

    int TextLeft => LogicalToDeviceUnits(12 + 12 + 10);
    int Pad => LogicalToDeviceUnits(12);

    /// <summary>Back to idle: hide, unless a sent/problem message is still on its timer.</summary>
    public void ShowIdle()
    {
        if (!_hide.Enabled) Hide();
    }

    /// <summary>Mic level 0..1 (RMS of the latest frame).</summary>
    public void SetLevel(float rms)
    {
        if (!_showLevel || !Visible) return;
        // Speech RMS is roughly 0.01–0.2; a log scale makes quiet speech visible.
        var v = rms <= 0 ? 0 : Math.Clamp((float)(1 + Math.Log10(rms) / 2.5), 0, 1);
        _level = Math.Max(v, _level * 0.75f); // fall back smoothly
        Invalidate();
    }

    void Set(string text, Color dot, bool level, int hideAfterMs, bool wrap = false)
    {
        if (Position == "Off" || _moving) return; // a dictation doesn't interrupt placing it
        _text = text;
        _dot = dot;
        _showLevel = level;
        _level = 0;
        _wrap = wrap;
        var oneLine = LogicalToDeviceUnits(40);
        var textWidth = Width - TextLeft - Pad;
        Height = wrap
            ? Math.Max(oneLine, TextRenderer.MeasureText(text, Font, new Size(textWidth, 0), Wrapped).Height + LogicalToDeviceUnits(18))
            : oneLine;
        _hide.Stop();
        if (hideAfterMs > 0) { _hide.Interval = hideAfterMs; _hide.Start(); }
        Place();
        if (!Visible) Show();
        // Re-assert topmost without activating: the game may have been brought to the front since.
        SetWindowPos(Handle, new IntPtr(-1) /* HWND_TOPMOST */, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010 /* NOSIZE|NOMOVE|NOACTIVATE */);
        Invalidate();
    }

    void Place()
    {
        // The monitor the game (the foreground window) is on.
        var area = Screen.FromHandle(GetForegroundWindow()).Bounds;
        if (Position == "Custom" && ParseCustom(Custom) is var (fx, fy))
        {
            // shortcut: fractions of whichever screen the game is on, not of the screen it was dragged on.
            Location = new Point(
                Math.Clamp(area.Left + (int)(fx * area.Width), area.Left, area.Right - Width),
                Math.Clamp(area.Top + (int)(fy * area.Height), area.Top, area.Bottom - Height));
            return;
        }
        var margin = LogicalToDeviceUnits(48);
        var x = Position.EndsWith("Left") ? area.Left + margin
              : Position.EndsWith("Right") ? area.Right - Width - margin
              : area.Left + (area.Width - Width) / 2;
        var y = Position.StartsWith("Bottom") ? area.Bottom - Height - LogicalToDeviceUnits(200) : area.Top + margin;
        Location = new Point(x, y);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        var pad = Pad;
        var dot = LogicalToDeviceUnits(12);

        using (var b = new SolidBrush(_dot))
            g.FillEllipse(b, pad, (Height - dot) / 2, dot, dot);

        var barWidth = _showLevel ? LogicalToDeviceUnits(90) : 0;
        var textRect = new Rectangle(TextLeft, 0, Width - TextLeft - pad - barWidth, Height);
        TextRenderer.DrawText(g, _text, Font, textRect, Color.White, _wrap ? Wrapped : OneLine);

        if (_showLevel)
        {
            var h = LogicalToDeviceUnits(6);
            var bar = new Rectangle(Width - pad - barWidth, (Height - h) / 2, barWidth, h);
            using var track = new SolidBrush(Color.FromArgb(60, 60, 66));
            using var fill = new SolidBrush(Good);
            g.FillRectangle(track, bar);
            g.FillRectangle(fill, bar with { Width = (int)(bar.Width * _level) });
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _hide.Dispose(); Font.Dispose(); }
        base.Dispose(disposing);
    }

    static (double, double)? ParseCustom(string? s)
    {
        var parts = s?.Split(',');
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        return parts is [var a, var b] && double.TryParse(a, inv, out var x) && double.TryParse(b, inv, out var y)
            ? (x, y) : null;
    }

    [DllImport("user32.dll")]
    static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    static extern int GetWindowLong(IntPtr hWnd, int index);

    [DllImport("user32.dll")]
    static extern int SetWindowLong(IntPtr hWnd, int index, int value);

    [DllImport("user32.dll")]
    static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
}
