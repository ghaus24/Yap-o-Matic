using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace YapOMatic;

/// <summary>
/// Small status label over the game: listening (with the mic level), working, what was sent, or what
/// went wrong. Click-through, never takes focus, no taskbar button. Shows over WoW in windowed or
/// windowed-fullscreen mode (not exclusive fullscreen, where nothing can).
/// <para>Two looks (<see cref="Style"/>): "Modern", a rounded dark pill with the goblin, a coloured dot
/// and a bar meter, drawn with per-pixel alpha (UpdateLayeredWindow) so its corners and shadow blend
/// with the game; and "Classic", the flat dark bar of 0.35 and before.</para>
/// </summary>
sealed class Overlay : Form
{
    // Classic
    static readonly Color Back = Color.FromArgb(20, 20, 24);
    static readonly Color Listening = Color.FromArgb(218, 54, 51);
    static readonly Color Working = Color.FromArgb(227, 179, 65);
    static readonly Color Good = Color.FromArgb(46, 160, 67);
    static readonly Color Bad = Color.FromArgb(218, 54, 51);

    // Modern
    static readonly Color PillBack = Color.FromArgb(240, 18, 20, 23); // the addon's box: 0.07, 0.08, 0.09 at 0.94
    static readonly Color PillText = Color.FromArgb(240, 240, 236);
    static readonly Color MListening = Color.FromArgb(247, 20, 20);
    static readonly Color MWorking = Color.FromArgb(251, 146, 1);
    static readonly Color MBad = Color.FromArgb(247, 20, 20);
    const int Bars = 8;

    readonly System.Windows.Forms.Timer _hide = new();
    Font _classicFont = new("Segoe UI", 11f, FontStyle.Regular);
    Font _modernFont = new("Segoe UI Semibold", 10.5f, FontStyle.Regular);
    double _ppu = 1; // pixels per unit: the label is measured in WoW's UI units when WoW's UI Scale is known
    readonly Bitmap _goblin;
    readonly float[] _history = new float[Bars];
    string _text = "";
    Color _dot = Listening;
    bool _showLevel;
    float _level;
    string _style = "Modern";

    /// <summary>"Off", or anything else for on (the settings say "Game").</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public string Position { get; set; } = "Game";

    /// <summary>
    /// Where the addon's confirm box opens, placed in game with /yom move (null: not placed, so the top middle,
    /// where the box starts too). The label goes in the same place, so the box covers it as it opens.
    /// </summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public YapOMatic.Core.AddonNames.BoxPlace? BoxPlace { get; set; }

    /// <summary>
    /// WoW's UI Scale (WTF\Config.wtf), or null. Known, the label is drawn at WoW's size: its sizes are in WoW's
    /// UI units, and the screen is 768 of them tall at scale 1, so it matches the game's own boxes (the addon's
    /// confirm box) and grows and shrinks with them. Unknown, it follows Windows' display scaling.
    /// </summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public double? WowUiScale { get; set; }

    /// <summary>
    /// How many of WoW's UI units tall its screen is, as the addon measured it (null: not known yet). Known, it
    /// sets the label's scale exactly (window height / this), whatever <see cref="WowUiScale"/> says.
    /// </summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public double? WowUnitsTall { get; set; }

    /// <summary>
    /// The font file the modern label's text is drawn in: Noto Sans, from the addon the app ships, which draws
    /// its confirm box in it too, so the two read as one. Null or unreadable: Segoe UI Semibold.
    /// </summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public string? FontFile { get; set; }

    System.Drawing.Text.PrivateFontCollection? _fonts;
    string? _fontLoaded;

    /// <summary>The modern label's font at <paramref name="px"/> pixels: <see cref="FontFile"/>'s, or Segoe UI Semibold.</summary>
    Font ModernFont(float px)
    {
        if (FontFile != _fontLoaded)
        {
            _fonts?.Dispose();
            _fonts = null;
            _fontLoaded = FontFile;
            if (FontFile is not null)
            {
                try { _fonts = new(); _fonts.AddFontFile(FontFile); }
                catch (Exception ex) when (ex is IOException or ArgumentException or ExternalException)
                {
                    Log.Error($"Couldn't load the font {FontFile}", ex);
                    _fonts?.Dispose();
                    _fonts = null;
                }
            }
        }
        return _fonts?.Families is [var family, ..]
            ? new Font(family, px, FontStyle.Regular, GraphicsUnit.Pixel)
            : new Font("Segoe UI Semibold", px, FontStyle.Regular, GraphicsUnit.Pixel);
    }

    /// <summary>Pixels for <paramref name="units"/> of WoW's UI (or logical pixels, when WoW's scale isn't known).</summary>
    int L(double units) => (int)Math.Round(units * _ppu);

    /// <summary>
    /// WoW's window, inside its frame, in screen coordinates (null when it isn't known or is minimised). The label
    /// is placed and sized in it, as WoW lays out its own interface; without it, the screen the game is on.
    /// </summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Func<Rectangle?>? GameArea { get; set; }

    Rectangle Area() => GameArea?.Invoke() is { Width: > 0, Height: > 0 } a ? a : Screen.FromHandle(GetForegroundWindow()).Bounds;

    /// <summary>Pixels per unit in WoW's window, and fonts to match: before each new message.</summary>
    void Rescale() => Rescale(Area());

    void Rescale(Rectangle area)
    {
        // Classic stays as it was. The addon's measure beats Config.wtf's UI Scale, which assumes 768 units at scale 1.
        var ppu = !Modern ? DeviceDpi / 96.0
                : WowUnitsTall is { } u ? area.Height / u
                : WowUiScale is { } s ? area.Height / 768.0 * s
                : DeviceDpi / 96.0;
        if (Math.Abs(ppu - _ppu) < 0.0005 && _scaled && FontFile == _fontLoaded) return;
        _scaled = true;
        _ppu = ppu;
        var (classic, modern) = (_classicFont, _modernFont);
        _classicFont = new Font("Segoe UI", (float)(14.67 * ppu), FontStyle.Regular, GraphicsUnit.Pixel);
        _modernFont = ModernFont((float)(12 * ppu)); // WoW's own text is 12
        Font = _classicFont;
        classic.Dispose();
        modern.Dispose();
    }

    bool _scaled;

    /// <summary>"Modern" (the rounded pill) or "Classic" (the flat bar).</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public string Style
    {
        get => _style;
        set
        {
            var style = value == "Classic" ? "Classic" : "Modern";
            if (style == _style) return;
            _style = style;
            // The two draw differently (window opacity against per-pixel alpha), and a window that has had its
            // opacity set can't take per-pixel alpha: start a new one.
            Opacity = Modern ? 1.0 : 0.9;
            Hide();
            if (IsHandleCreated) RecreateHandle();
        }
    }

    bool Modern => _style == "Modern";

    public Overlay()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        BackColor = Back;
        DoubleBuffered = true;
        Font = _classicFont;
        _ppu = DeviceDpi / 96.0;
        Size = new Size(L(420), L(40));
        using (var icon = new Icon(AppIcons.App(), 64, 64)) _goblin = icon.ToBitmap();
        _hide.Tick += (_, _) => { _hide.Stop(); Hide(); };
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

    enum Kind { Listening, Working, Bad }

    Color DotColour(Kind k) => (Modern, k) switch
    {
        (true, Kind.Listening) => MListening, (true, Kind.Working) => MWorking, (true, _) => MBad,
        (false, Kind.Listening) => Listening, (false, Kind.Working) => Working, _ => Bad,
    };

    public void ShowListening() => Set("Listening", Kind.Listening, level: true, hideAfterMs: 0);
    public void ShowTranscribing() => Set(Modern ? "Typing it up…" : "Transcribing…", Kind.Working, level: false, hideAfterMs: 0);
    // Problems wrap: the advice at the end matters.
    public void ShowProblem(string text) => Set(text, Kind.Bad, level: false, hideAfterMs: 6000, wrap: true);

    bool _wrap;
    const TextFormatFlags OneLine = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine;
    const TextFormatFlags Wrapped = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak;

    int TextLeft => L(12 + 12 + 10);
    int Pad => L(12);

    /// <summary>Hide now, whatever is showing (the addon's confirm box is taking over).</summary>
    public void Clear()
    {
        _hide.Stop();
        Hide();
    }

    /// <summary>Back to idle: hide, unless a sent/problem message is still on its timer.</summary>
    public void ShowIdle()
    {
        if (!_hide.Enabled) Hide();
    }

    /// <summary>Mic level 0..1 (RMS of the latest frame).</summary>
    public void SetLevel(float rms)
    {
        if (!_showLevel || !Visible) return;
        // Speech RMS is roughly 0.01–0.2. On a log scale from about 0.0025 (a quiet room: nothing) to 0.06
        // (ordinary speech: full height), so even quiet speech moves the bars a good way.
        var v = rms <= 0 ? 0 : Math.Clamp((float)((Math.Log10(rms) + 2.6) / 1.4), 0, 1);
        _level = Math.Max(v, _level * 0.75f); // fall back smoothly
        Array.Copy(_history, 1, _history, 0, Bars - 1);
        _history[Bars - 1] = _level;
        Redraw();
    }

    void Set(string text, Kind kind, bool level, int hideAfterMs, bool wrap = false)
    {
        if (Position == "Off") return;
        Rescale();
        _text = Modern || kind != Kind.Listening ? text : "Listening…";
        _dot = DotColour(kind);
        _showLevel = level;
        _level = 0;
        Array.Clear(_history);
        _wrap = wrap;
        if (Modern) SizeModern();
        else
        {
            Size = new Size(L(420), Height);
            var oneLine = L(40);
            var textWidth = Width - TextLeft - Pad;
            Height = wrap
                ? Math.Max(oneLine, TextRenderer.MeasureText(text, Font, new Size(textWidth, 0), Wrapped).Height + L(18))
                : oneLine;
        }
        _hide.Stop();
        if (hideAfterMs > 0) { _hide.Interval = hideAfterMs; _hide.Start(); }
        Place();
        if (!Visible) Show();
        // Re-assert topmost without activating: the game may have been brought to the front since.
        SetWindowPos(Handle, new IntPtr(-1) /* HWND_TOPMOST */, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010 /* NOSIZE|NOMOVE|NOACTIVATE */);
        Redraw();
    }

    void Redraw()
    {
        if (Modern) RenderModern(); else Invalidate();
    }

    protected override void OnLocationChanged(EventArgs e)
    {
        base.OnLocationChanged(e);
        if (Modern && Visible) RenderModern();
    }

    void Place()
    {
        // WoW's window (or the screen the game is on), and the box's point in it: the label puts the same point
        // of itself (not of its shadow) there. Not placed: the top middle, 48 units down, where the box starts.
        var area = Area();
        var s = Modern ? Shadow : 0;
        var (point, fx, fy) = BoxPlace is { } b ? (b.Point, b.X, b.Y) : ("TOP", 0.0, -L(EdgeMargin) / (double)area.Height);
        double Across(double left, double right) => point.EndsWith("LEFT") ? left : point.EndsWith("RIGHT") ? right : (left + right) / 2;
        double Down(double top, double bottom) => point.StartsWith("TOP") ? top : point.StartsWith("BOTTOM") ? bottom : (top + bottom) / 2;
        var x = Across(area.Left, area.Right) + fx * area.Width;
        var y = Down(area.Top, area.Bottom) - fy * area.Height; // WoW's y counts up
        var (w, h) = (Width - 2 * s, Height - 2 * s);
        var left = x - Across(0, w);
        var top = y - Down(0, h);
        Location = new Point(
            Math.Clamp((int)Math.Round(left) - s, area.Left - s, Math.Max(area.Left - s, area.Right - w - s)),
            Math.Clamp((int)Math.Round(top) - s, area.Top - s, Math.Max(area.Top - s, area.Bottom - h - s)));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Modern) return; // drawn by RenderModern
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        var pad = Pad;
        var dot = L(12);

        using (var b = new SolidBrush(_dot))
            g.FillEllipse(b, pad, (Height - dot) / 2, dot, dot);

        var barWidth = _showLevel ? L(90) : 0;
        var textRect = new Rectangle(TextLeft, 0, Width - TextLeft - pad - barWidth, Height);
        TextRenderer.DrawText(g, _text, Font, textRect, Color.White, _wrap ? Wrapped : OneLine);

        if (_showLevel)
        {
            var h = L(6);
            var bar = new Rectangle(Width - pad - barWidth, (Height - h) / 2, barWidth, h);
            using var track = new SolidBrush(Color.FromArgb(60, 60, 66));
            using var fill = new SolidBrush(Good);
            g.FillRectangle(track, bar);
            g.FillRectangle(fill, bar with { Width = (int)(bar.Width * _level) });
        }
    }

    // ---- Modern: the pill

    // In WoW's UI units: the label's distance from the top when the box hasn't been placed, its height (the
    // addon's confirm box's, CARD_H in Core.lua) and its widest. Its colour is the box's, with no shadow or
    // outline as the box has none (ShadowMargin is kept for the drawing's room around it).
    const int EdgeMargin = 48, ShadowMargin = 0;
    const int LabelHeight = 36, LabelWidth = 420;

    int Shadow => L(ShadowMargin);      // room around the pill for its shadow
    int PillHeight => L(LabelHeight);
    int LogoBox => L(30);
    int MeterWidth => Bars * L(3) + (Bars - 1) * L(2);
    int MaxPill => L(LabelWidth);

    const StringFormatFlags NoWrap = StringFormatFlags.NoWrap;

    int TextX => L(4) + LogoBox + L(7) + L(7) + L(6); // logo, gap, dot, gap

    /// <summary>Sizes the window to the pill: as wide as its text needs, up to <see cref="MaxPill"/>.</summary>
    void SizeModern()
    {
        using var g = CreateGraphics();
        var tail = (_showLevel ? L(8) + MeterWidth : 0) + L(10);
        var maxText = MaxPill - TextX - tail;
        var one = g.MeasureString(_text, _modernFont, int.MaxValue, new StringFormat(NoWrap));
        int w, h;
        if (_wrap && one.Width > maxText)
        {
            var many = g.MeasureString(_text, _modernFont, maxText);
            w = MaxPill;
            h = Math.Max(PillHeight, (int)Math.Ceiling(many.Height) + L(12));
        }
        else
        {
            w = TextX + Math.Min((int)Math.Ceiling(one.Width) + 1, maxText) + tail;
            h = PillHeight;
        }
        Size = new Size(w + 2 * Shadow, h + 2 * Shadow);
    }

    void RenderModern()
    {
        if (!IsHandleCreated || Width <= 0 || Height <= 0) return;
        using var bmp = new Bitmap(Width, Height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Transparent);
            DrawModern(g);
        }
        Ulw(bmp);
    }

    void DrawModern(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

        var s = Shadow;
        var pill = new RectangleF(s, s, Width - 2 * s, Height - 2 * s);
        var radius = Math.Min(pill.Height / 2, L(LabelHeight / 2.0)); // round ends, like the box's

        using (var path = Theme.Rounded(pill, radius))
        {
            using var back = new SolidBrush(PillBack);
            g.FillPath(back, path);
        }

        // The goblin: in the middle of a one-line pill, at the top of a taller one.
        var top = pill.Height > PillHeight ? pill.Y + L(3) : pill.Y + (pill.Height - LogoBox) / 2f;
        g.DrawImage(_goblin, pill.X + L(4), top, LogoBox, LogoBox);

        var lineMid = top + LogoBox / 2f;
        var dot = L(7);
        var dx = pill.X + L(4) + LogoBox + L(7);
        using (var b = new SolidBrush(_dot)) g.FillEllipse(b, dx, lineMid - dot / 2f, dot, dot);

        var tail = (_showLevel ? L(8) + MeterWidth : 0) + L(10);
        var textRect = new RectangleF(pill.X + TextX, pill.Y, pill.Width - TextX - tail, pill.Height);
        using (var fmt = new StringFormat { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter })
        {
            if (!(_wrap && pill.Height > PillHeight)) fmt.FormatFlags = NoWrap;
            using var b = new SolidBrush(PillText);
            g.DrawString(_text, _modernFont, b, textRect, fmt);
        }

        if (_showLevel)
        {
            var bx = pill.Right - L(10) - MeterWidth;
            var max = L(LabelHeight - 10); // most of the label's height
            using var b = new SolidBrush(MListening);
            for (var i = 0; i < Bars; i++)
            {
                var h = Math.Max(L(3), _history[i] * max);
                using var bar = Theme.Rounded(new RectangleF(bx + i * L(5), lineMid - h / 2, L(3), h), L(1.5));
                g.FillPath(b, bar);
            }
        }
    }

    /// <summary>Puts the picture on screen with its own alpha: rounded corners and shadow over the game.</summary>
    void Ulw(Bitmap bmp)
    {
        var screen = GetDC(IntPtr.Zero);
        var mem = CreateCompatibleDC(screen);
        var hbmp = bmp.GetHbitmap(Color.FromArgb(0));
        var old = SelectObject(mem, hbmp);
        try
        {
            var size = new SIZE { cx = bmp.Width, cy = bmp.Height };
            var src = new POINT();
            var dst = new POINT { x = Left, y = Top };
            var blend = new BLENDFUNCTION { BlendOp = 0, SourceConstantAlpha = 255, AlphaFormat = 1 /* AC_SRC_ALPHA */ };
            UpdateLayeredWindow(Handle, screen, ref dst, ref size, mem, ref src, 0, ref blend, 2 /* ULW_ALPHA */);
        }
        finally
        {
            SelectObject(mem, old);
            DeleteObject(hbmp);
            DeleteDC(mem);
            ReleaseDC(IntPtr.Zero, screen);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _hide.Dispose(); _classicFont.Dispose(); _modernFont.Dispose(); _goblin.Dispose(); _fonts?.Dispose(); }
        base.Dispose(disposing);
    }

    [StructLayout(LayoutKind.Sequential)] struct POINT { public int x, y; }
    [StructLayout(LayoutKind.Sequential)] struct SIZE { public int cx, cy; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }

    [DllImport("user32.dll")]
    static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

    [DllImport("user32.dll")]
    static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);

    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr hdc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr hdc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
}
