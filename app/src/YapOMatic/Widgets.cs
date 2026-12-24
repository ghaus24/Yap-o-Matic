// No designer: these controls are built in code, so designer serialization (WFO1000) doesn't apply.
#pragma warning disable WFO1000
using System.Drawing.Drawing2D;
using static YapOMatic.Ui;

namespace YapOMatic;

// Hand-drawn controls for the main window: WinForms has no switch, no modern slider, no folder tabs that
// can be coloured and no rounded group boxes, and its own trackbar and checkboxes look dated.

/// <summary>Children one under another at the panel's width; the panel takes the height they need.</summary>
class Stack : Panel
{
    public int Gap { get; set; }

    public Stack(int width) { Width = width; DoubleBuffered = true; Margin = Padding.Empty; }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        var y = Padding.Top;
        var first = true;
        foreach (Control c in Controls)
        {
            if (!c.Visible) continue;
            if (!first) y += Gap;
            first = false;
            y += c.Margin.Top;
            var w = Width - Padding.Horizontal - c.Margin.Horizontal;
            if (c is Label { AutoSize: true } l)
            {
                l.MaximumSize = new Size(w, 0);
                l.Location = new Point(Padding.Left + c.Margin.Left, y);
            }
            else c.SetBounds(Padding.Left + c.Margin.Left, y, w, c.Height);
            y = c.Bottom + c.Margin.Bottom;
        }
        // At least MinimumSize's height: Columns stretches side-by-side boxes to the same height.
        var h = Math.Max(y + Padding.Bottom, MinimumSize.Height);
        if (Height != h) Height = h;
    }
}

/// <summary>A group box: a rounded outline with its title in the top edge, in the heading colour.</summary>
sealed class Card : Stack
{
    readonly Theme _t;
    string? _title;

    /// <summary>The title in the top edge. A box made without one has no room for one.</summary>
    public string? Title { get => _title; set { _title = value; Invalidate(); } }

    public Card(Theme t, int width, string? title = null) : base(width)
    {
        _t = t;
        _title = title;
        BackColor = t.Card;
        ForeColor = t.Text;
        var top = title is null ? S(8) : TextRenderer.MeasureText(title, t.Legend).Height + S(2);
        Padding = new Padding(S(2), top, S(2), S(6));
        Margin = new Padding(0, 0, 0, S(16));
    }

    public Card Add(params Control[] rows) { Controls.AddRange(rows); return this; }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor); // the page's colour: a box is an outline on it
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var legend = _title is null ? Size.Empty : TextRenderer.MeasureText(_title, _t.Legend);
        var top = legend.Height / 2f;
        using var path = Theme.Rounded(new RectangleF(0.5f, top + 0.5f, Width - 1.5f, Height - top - 1.5f), S(12));
        using var pen = new Pen(_t.GroupBorder);
        g.DrawPath(pen, path);
        if (_title is null) return;
        var r = new Rectangle(S(12), 0, legend.Width + S(8), legend.Height);
        using (var gap = new SolidBrush(BackColor)) g.FillRectangle(gap, r);
        TextRenderer.DrawText(g, _title, _t.Legend, r, _t.Heading, TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.NoPrefix);
    }

    protected override void OnLayout(LayoutEventArgs e) { base.OnLayout(e); Invalidate(); }
}

/// <summary>Two boxes side by side, as tall as the taller of them.</summary>
sealed class Columns : Panel
{
    readonly Stack _left, _right;
    public int Gap { get; set; } = S(16);
    /// <summary>The left box's share of the width.</summary>
    public double LeftShare { get; set; } = 0.5;

    public Columns(Stack left, Stack right)
    {
        (_left, _right) = (left, right);
        Margin = new Padding(0, 0, 0, S(16));
        foreach (var c in new[] { left, right }) { c.Margin = Padding.Empty; Controls.Add(c); c.SizeChanged += (_, _) => PerformLayout(); }
    }

    bool _busy;

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (_busy) return;
        _busy = true;
        try
        {
            var w = (int)((Width - Gap) * LeftShare);
            foreach (var c in new[] { _left, _right }) c.MinimumSize = Size.Empty;
            _left.SetBounds(0, 0, w, _left.Height);
            _right.SetBounds(w + Gap, 0, Width - w - Gap, _right.Height);
            _left.PerformLayout(); _right.PerformLayout();
            var h = Math.Max(_left.Height, _right.Height);
            foreach (var c in new[] { _left, _right }) { c.MinimumSize = new Size(0, h); c.PerformLayout(); }
            if (Height != h) Height = h;
        }
        finally { _busy = false; }
    }
}

/// <summary>
/// One line of a card: an icon or badge on the left, a title with a line of explanation under it, and a
/// control on the right. A clickable row (no control of its own) shows a chevron and lights up under the mouse.
/// </summary>
sealed class Row : Panel
{
    readonly Theme _t;
    public Label Title { get; }
    public Label Sub { get; }
    public Control? LeftPart { get; }
    public Control? RightPart { get; private set; }
    public event Action? Clicked;
    bool _hover;

    public Row(Theme t, string title, string? sub = null, Control? left = null, Control? right = null, string? glyph = null)
    {
        _t = t;
        DoubleBuffered = true;
        Margin = Padding.Empty;
        Title = new Label { Text = title, AutoSize = true, Font = t.Body, ForeColor = t.Text, UseMnemonic = false };
        Sub = new Label { Text = sub ?? "", AutoSize = true, Font = t.Small, ForeColor = t.SubText, Visible = !string.IsNullOrEmpty(sub), UseMnemonic = false };
        LeftPart = left ?? (glyph is null ? null : Icon(t, glyph));
        Controls.Add(Title);
        Controls.Add(Sub);
        if (LeftPart is not null) Controls.Add(LeftPart);
        SetRight(right);
        Height = S(60);
    }

    public static Label Icon(Theme t, string glyph, Color? color = null) =>
        new() { Text = glyph, Font = t.Icons, AutoSize = true, ForeColor = color ?? t.Text, UseMnemonic = false };

    public void SetRight(Control? right)
    {
        if (RightPart is not null) Controls.Remove(RightPart);
        RightPart = right;
        if (right is not null)
        {
            Controls.Add(right);
            // Switches and sliders are named by their row, for screen readers.
            if (right is ToggleSwitch or Slider) right.Text = right.AccessibleName = Title.Text;
        }
        PerformLayout();
    }

    public void SetSub(string? text, Color? color = null)
    {
        Sub.Text = text ?? "";
        Sub.ForeColor = color ?? _t.SubText;
        Sub.Visible = !string.IsNullOrEmpty(text);
        PerformLayout();
    }

    /// <summary>The whole row acts as a button, with a chevron on the right unless told otherwise.</summary>
    public Row AsLink(Action onClick, bool chevron = true)
    {
        if (RightPart is null && chevron) SetRight(Icon(_t, Glyph.Chevron, _t.SubText));
        Cursor = Cursors.Hand;
        Clicked += onClick;
        foreach (Control c in Controls)
        {
            c.Cursor = Cursors.Hand;
            c.Click += (_, _) => Clicked?.Invoke();
            c.MouseEnter += (_, _) => Hover(true);
            c.MouseLeave += (_, _) => Hover(ClientRectangle.Contains(PointToClient(MousePosition)));
        }
        return this;
    }

    protected override void OnClick(EventArgs e) { base.OnClick(e); Clicked?.Invoke(); }
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); if (Clicked is not null) Hover(true); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Hover(ClientRectangle.Contains(PointToClient(MousePosition))); }

    void Hover(bool on)
    {
        if (Clicked is null || on == _hover) return;
        _hover = on;
        BackColor = on ? _t.CardHover : Color.Empty;
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        int pad = S(16), vpad = S(11), gap = S(14);
        var x = pad;
        if (LeftPart is not null) x += Math.Max(LeftPart.Width, S(20)) + gap;
        var rightW = RightPart?.Width ?? 0;
        var textW = Math.Max(S(80), Width - x - pad - (RightPart is null ? 0 : rightW + gap));
        Title.MaximumSize = new Size(textW, 0);
        Sub.MaximumSize = new Size(textW, 0);
        var textH = Title.PreferredHeight(textW) + (Sub.Visible ? S(1) + Sub.PreferredHeight(textW) : 0);
        var h = Math.Max(S(56), Math.Max(textH, Math.Max(RightPart?.Height ?? 0, LeftPart?.Height ?? 0)) + 2 * vpad);
        var top = (h - textH) / 2;
        Title.Location = new Point(x, top);
        Sub.Location = new Point(x, top + Title.PreferredHeight(textW) + S(1));
        LeftPart?.Location = new Point(pad + (Math.Max(LeftPart.Width, S(20)) - LeftPart.Width) / 2, (h - LeftPart.Height) / 2);
        RightPart?.Location = new Point(Width - pad - rightW, (h - RightPart.Height) / 2);
        if (Height != h) Height = h;
    }
}

static class LabelExtensions
{
    public static int PreferredHeight(this Label l, int width) =>
        l.GetPreferredSize(new Size(width, 0)).Height;
}

/// <summary>Windows 11's on/off switch, with "On" or "Off" beside it.</summary>
sealed class ToggleSwitch : Control
{
    readonly Theme _t;
    bool _checked;
    public event Action? CheckedChanged;

    public ToggleSwitch(Theme t, bool on = false)
    {
        _t = t;
        _checked = on;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
        TabStop = true;
        Cursor = Cursors.Hand;
        Font = t.Body;
        Size = new Size(S(40) + S(12) + TextRenderer.MeasureText("Off", Font).Width, S(28));
    }

    public bool Checked
    {
        get => _checked;
        set { if (_checked == value) return; _checked = value; Invalidate(); CheckedChanged?.Invoke(); }
    }

    protected override void OnClick(EventArgs e) { base.OnClick(e); Focus(); Checked = !Checked; }
    protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.KeyCode == Keys.Space) Checked = !Checked; }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var track = new RectangleF(Width - S(40) - 1.5f, (Height - S(20)) / 2f, S(40), S(20));
        TextRenderer.DrawText(g, Checked ? "On" : "Off", Font, new Rectangle(0, 0, (int)track.X - S(10), Height), _t.Text,
            TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        using var path = Theme.Rounded(track, track.Height / 2);
        var knob = S(12f);
        var ky = track.Y + (track.Height - knob) / 2;
        if (Checked)
        {
            using var fill = new SolidBrush(_t.Accent);
            using var kb = new SolidBrush(_t.OnAccent);
            g.FillPath(fill, path);
            g.FillEllipse(kb, track.Right - knob - S(4), ky, knob, knob);
        }
        else
        {
            using var pen = new Pen(_t.Track, Math.Max(1, S(1)));
            using var kb = new SolidBrush(_t.Track);
            g.DrawPath(pen, path);
            g.FillEllipse(kb, track.X + S(4), ky, knob, knob);
        }
        if (Focused && ShowFocusCues)
        {
            var f = track; f.Inflate(S(3), S(3));
            using var fp = Theme.Rounded(f, f.Height / 2);
            using var pen = new Pen(_t.Text, Math.Max(1, S(1.5f)));
            g.DrawPath(pen, fp);
        }
    }
}

/// <summary>A slider in Windows 11's style. Arrow keys move it a step, Page Up and Down ten.</summary>
sealed class Slider : Control
{
    readonly Theme _t;
    double _value;
    public double Minimum { get; init; }
    public double Maximum { get; init; } = 100;
    public double Step { get; init; } = 1;
    public event Action? ValueChanged;

    public Slider(Theme t)
    {
        _t = t;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
        TabStop = true;
        Size = new Size(S(220), S(28));
    }

    public double Value
    {
        get => _value;
        set
        {
            var v = Math.Clamp(Math.Round((value - Minimum) / Step) * Step + Minimum, Minimum, Maximum);
            if (Math.Abs(v - _value) < 1e-9) return;
            _value = v;
            Invalidate();
            ValueChanged?.Invoke();
        }
    }

    float Thumb => S(20);
    RectangleF Track => new(Thumb / 2, Height / 2f - S(2), Width - Thumb, S(4));
    float X => Track.X + (float)((_value - Minimum) / (Maximum - Minimum)) * Track.Width;

    void SetFrom(int x) => Value = Minimum + Math.Clamp((x - Track.X) / Track.Width, 0, 1) * (Maximum - Minimum);

    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); Focus(); if (e.Button == MouseButtons.Left) SetFrom(e.X); }
    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (e.Button == MouseButtons.Left) SetFrom(e.X); }
    protected override bool IsInputKey(Keys k) => k is Keys.Left or Keys.Right or Keys.Up or Keys.Down || base.IsInputKey(k);
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var steps = e.KeyCode switch
        {
            Keys.Left or Keys.Down => -1, Keys.Right or Keys.Up => 1, Keys.PageDown => -10, Keys.PageUp => 10,
            Keys.Home => int.MinValue / 2, Keys.End => int.MaxValue / 2, _ => 0,
        };
        if (steps != 0) Value += steps * Step;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var track = Track;
        using (var rest = new SolidBrush(_t.Track))
        using (var restPath = Theme.Rounded(track, track.Height / 2)) g.FillPath(rest, restPath);
        var done = track with { Width = X - track.X };
        using (var fill = new SolidBrush(_t.Accent))
        using (var donePath = Theme.Rounded(done, done.Height / 2)) if (done.Width > 0) g.FillPath(fill, donePath);
        var r = new RectangleF(X - Thumb / 2, Height / 2f - Thumb / 2, Thumb, Thumb);
        using (var outer = new SolidBrush(_t.Card)) g.FillEllipse(outer, r);
        using (var ring = new Pen(_t.Border)) g.DrawEllipse(ring, r);
        var inner = r; inner.Inflate(-S(5), -S(5));
        using (var dot = new SolidBrush(_t.Accent)) g.FillEllipse(dot, inner);
        if (Focused && ShowFocusCues)
        {
            var f = r; f.Inflate(S(2), S(2));
            using var pen = new Pen(_t.Text, Math.Max(1, S(1.5f)));
            g.DrawEllipse(pen, f);
        }
    }
}

/// <summary>
/// A slider with a number box beside it, kept in step both ways: the box shows the value as the slider moves,
/// and a number typed in moves the slider when Enter is pressed or the box is left (Up and Down step it). A
/// typed number is kept to the slider's limits and rounded to its step; text that isn't a number is undone.
/// </summary>
sealed class SliderInput : FlowLayoutPanel
{
    public Slider Slider { get; }
    readonly TextBox _box;
    readonly int _decimals;

    public SliderInput(Theme t, Slider slider, string name, string unit)
    {
        Slider = slider;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        WrapContents = false;
        Margin = Padding.Empty;
        slider.Width = S(190);
        slider.Margin = new Padding(0, S(2), S(10), 0);
        slider.Text = slider.AccessibleName = name;
        _decimals = slider.Step < 1 ? 1 : 0;
        _box = new TextBox
        {
            Width = S(48), Font = t.Body, TextAlign = HorizontalAlignment.Right,
            BackColor = t.KeyFace, ForeColor = t.Text, BorderStyle = BorderStyle.FixedSingle,
            Margin = new Padding(0, S(1), S(6), 0), AccessibleName = $"{name}, in {unit}",
        };
        var label = new Label { Text = unit, AutoSize = true, Font = t.Body, ForeColor = t.SubText, Margin = new Padding(0, S(5), 0, 0), UseMnemonic = false };
        Controls.AddRange([slider, _box, label]);
        ShowValue();
        slider.ValueChanged += ShowValue;
        _box.Leave += (_, _) => Commit();
        _box.KeyDown += (_, e) =>
        {
            switch (e.KeyCode)
            {
                case Keys.Enter: Commit(); _box.SelectAll(); break;
                case Keys.Escape: ShowValue(); _box.SelectAll(); break;
                case Keys.Up: Commit(); slider.Value += slider.Step; break;
                case Keys.Down: Commit(); slider.Value -= slider.Step; break;
                default: return;
            }
            e.Handled = e.SuppressKeyPress = true; // no ding on Enter
        };
    }

    void Commit()
    {
        var text = _box.Text.Trim().Replace(',', '.');
        if (double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v))
            Slider.Value = Math.Clamp(v, Slider.Minimum, Slider.Maximum);
        ShowValue(); // the value it ended up at: clamped, rounded, or unchanged if the text wasn't a number
    }

    void ShowValue() => _box.Text = Slider.Value.ToString(_decimals == 0 ? "0" : "0.0");
}

/// <summary>A key combination drawn as keyboard keys: "Ctrl+Shift+D" as three caps.</summary>
sealed class KeyCaps : Control
{
    readonly Theme _t;
    string[] _keys = [];

    public KeyCaps(Theme t)
    {
        _t = t;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
        Font = t.Strong;
        Height = S(30);
    }

    /// <summary>Null or empty shows "None".</summary>
    public string? Keys
    {
        get => _keys.Length == 0 ? null : string.Join("+", _keys);
        set
        {
            _keys = string.IsNullOrWhiteSpace(value) ? [] : value.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            Width = _keys.Length == 0
                ? TextRenderer.MeasureText("None", Font).Width + S(4)
                : _keys.Sum(k => Cap(k)) + S(6) * (_keys.Length - 1) + 1;
            Invalidate();
        }
    }

    int Cap(string k) => Math.Max(S(30), TextRenderer.MeasureText(k, Font).Width + S(14));

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        if (_keys.Length == 0)
        {
            TextRenderer.DrawText(g, "None", Font, ClientRectangle, _t.SubText, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
            return;
        }
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var x = 0f;
        foreach (var k in _keys)
        {
            var w = Cap(k);
            var r = new RectangleF(x + 0.5f, 0.5f, w - 1, Height - 1.5f);
            using (var under = Theme.Rounded(r, S(6)))
            using (var shade = new SolidBrush(_t.KeyEdge)) g.FillPath(shade, under);
            var top = r with { Height = r.Height - S(2) };
            using (var face = Theme.Rounded(top, S(6)))
            using (var fill = new SolidBrush(_t.KeyFace))
            using (var pen = new Pen(_t.KeyEdge))
            {
                g.FillPath(fill, face);
                g.DrawPath(pen, face);
            }
            TextRenderer.DrawText(g, k, Font, Rectangle.Round(top), _t.Text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            x += w + S(6);
        }
    }
}

enum Tone { Good, Bad, Busy, Neutral, Accent }

/// <summary>A filled circle with an icon or a number: a status at a glance.</summary>
sealed class Badge : Control
{
    readonly Theme _t;
    string _text = "";
    Tone _tone;
    bool _number;

    public Badge(Theme t, int diameter)
    {
        _t = t;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
        Size = new Size(diameter, diameter);
        Font = diameter >= S(40) ? t.IconsLarge : t.Icons;
    }

    public Badge Set(Tone tone, string glyph) { (_tone, _text, _number) = (tone, glyph, false); Invalidate(); return this; }
    public Badge SetNumber(Tone tone, int n) { (_tone, _text, _number) = (tone, n.ToString(), true); Invalidate(); return this; }

    protected override void OnPaint(PaintEventArgs e)
    {
        var (fore, back) = _tone switch
        {
            Tone.Good => (_t.OnAccent, _t.GoodBack),
            Tone.Bad => (_t.Bad, _t.BadBack),
            Tone.Busy => (_t.Busy, _t.BusyBack),
            Tone.Accent => (_t.OnAccent, _t.Accent),
            _ => (_t.Neutral, _t.NeutralBack),
        };
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var b = new SolidBrush(back)) g.FillEllipse(b, 0, 0, Width - 1, Height - 1);
        TextRenderer.DrawText(g, _text, _number ? _t.Strong : Font, new Rectangle(0, 0, Width, Height), fore,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }
}

/// <summary>
/// A folder tab over a <see cref="Notebook"/>'s page. The open one is the page's colour with a green line
/// on top and runs into the page; the others sit a little lower, behind the page's top edge.
/// </summary>
sealed class NavItem : Control
{
    readonly Theme _t;
    bool _selected, _hover;

    public NavItem(Theme t, string text)
    {
        _t = t;
        Text = text;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
        TabStop = true;
        Font = t.Strong;
        Size = new Size(TextRenderer.MeasureText(text, t.Strong).Width + S(34), Notebook.TabHeight + 1);
        Cursor = Cursors.Hand;
        AccessibleRole = AccessibleRole.PageTab;
        AccessibleName = text;
    }

    public bool Selected { get => _selected; set { _selected = value; Invalidate(); } }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.KeyCode is Keys.Space or Keys.Enter) OnClick(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(_t.Window);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var top = _selected ? 0f : S(3f);
        var bottom = Height - 1f; // the page's top edge
        var r = new RectangleF(0.5f, top + 0.5f, Width - 1.5f, bottom - top + (_selected ? 1 : 0));
        using var path = TopRounded(r, S(10));
        using (var fill = new SolidBrush(_selected ? _t.Panel : _hover ? _t.KeyFace : _t.Tab)) g.FillPath(fill, path);
        using (var pen = new Pen(_t.GroupBorder)) g.DrawPath(pen, path);
        g.SmoothingMode = SmoothingMode.None;
        if (_selected)
        {
            // Runs into the page: no edge under it, and a short green bar on top, as wide as the name.
            using (var b = new SolidBrush(_t.Panel)) g.FillRectangle(b, 1, Height - 2, Width - 2, 2);
            using var accent = new SolidBrush(_t.Accent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var barW = TextRenderer.MeasureText(Text, Font).Width + S(4);
            var bar = new RectangleF((Width - barW) / 2f, 0, barW, S(3));
            using var line = Theme.Rounded(bar, bar.Height / 2);
            g.FillPath(accent, line);
            g.SmoothingMode = SmoothingMode.None;
        }
        else
        {
            using var pen = new Pen(_t.GroupBorder);
            g.DrawLine(pen, 0, Height - 1, Width, Height - 1);
        }
        var text = new Rectangle(0, (int)top, Width, Height - (int)top - 1);
        TextRenderer.DrawText(g, Text, Font, text, _selected ? _t.Text : _t.TabText,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        if (Focused && ShowFocusCues)
        {
            var f = Rectangle.Inflate(text, -S(5), -S(5));
            ControlPaint.DrawFocusRectangle(g, f, _t.Text, _t.Panel);
        }
    }

    static GraphicsPath TopRounded(RectangleF r, float radius)
    {
        var p = new GraphicsPath();
        var d = Math.Min(radius * 2, Math.Min(r.Width, r.Height * 2));
        p.AddLine(r.X, r.Bottom, r.X, r.Y + d / 2);
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddLine(r.Right, r.Y + d / 2, r.Right, r.Bottom);
        return p;
    }
}

/// <summary>
/// Folder tabs over a rounded page that scrolls. Add the tabs with <see cref="AddTab"/>; put the open page in
/// <see cref="Page"/>.
/// </summary>
sealed class Notebook : Panel
{
    public static int TabHeight => S(38);
    readonly Theme _t;
    readonly List<NavItem> _tabs = [];
    /// <summary>The open page's container: scrolls, in the page colour, inside the outline.</summary>
    public Panel Page { get; }

    public Notebook(Theme t)
    {
        _t = t;
        DoubleBuffered = true;
        ResizeRedraw = true;
        BackColor = t.Window;
        Page = new Panel { AutoScroll = true, BackColor = t.Panel };
        Controls.Add(Page);
    }

    public void AddTab(NavItem tab) { _tabs.Add(tab); Controls.Add(tab); PerformLayout(); }

    /// <summary>The page's inner width, for laying out pages to fit.</summary>
    public static int Inset => S(8);

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        var x = S(10);
        foreach (var t in _tabs) { t.Location = new Point(x, 0); x += t.Width + S(4); }
        Page.Bounds = new Rectangle(Inset, TabHeight + Inset, Math.Max(0, Width - 2 * Inset), Math.Max(0, Height - TabHeight - 2 * Inset));
        foreach (var t in _tabs) t.BringToFront();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new RectangleF(0.5f, TabHeight + 0.5f, Width - 1.5f, Height - TabHeight - 1.5f);
        float d = S(24);
        using var p = new GraphicsPath();
        p.AddLine(r.X, r.Y, r.Right - d / 2, r.Y);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        using (var fill = new SolidBrush(_t.Panel)) g.FillPath(fill, p);
        using (var pen = new Pen(_t.GroupBorder)) g.DrawPath(pen, p);
    }
}

/// <summary>
/// Makes a control let the mouse through to the window under it (WM_NCHITTEST answers HTTRANSPARENT), so a
/// window without a title bar can treat its header, labels and all, as one: the form decides what it is.
/// </summary>
sealed class ClickThrough : NativeWindow
{
    ClickThrough(Control c)
    {
        if (c.IsHandleCreated) AssignHandle(c.Handle);
        c.HandleCreated += (_, _) => AssignHandle(c.Handle);
        c.HandleDestroyed += (_, _) => ReleaseHandle();
    }

    /// <summary>The control and everything in it, including what's added later, except the controls in <paramref name="keep"/>.</summary>
    public static void Apply(Control c, ISet<Control> keep)
    {
        if (keep.Contains(c)) return;
        _ = new ClickThrough(c);
        foreach (Control child in c.Controls) Apply(child, keep);
        c.ControlAdded += (_, e) => { if (e.Control is { } added) Apply(added, keep); };
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x84) { m.Result = -1; return; } // WM_NCHITTEST → HTTRANSPARENT
        base.WndProc(ref m);
    }
}

/// <summary>A minimise or close button for a window without a title bar, drawn like Windows' own.</summary>
sealed class CaptionButton : Control
{
    readonly Theme _t;
    readonly bool _close;
    bool _hover, _down;

    public CaptionButton(Theme t, bool close)
    {
        _t = t;
        _close = close;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        Size = new Size(S(46), S(32));
        Font = new Font(t.Icons.FontFamily, 7.5f);
        AccessibleRole = AccessibleRole.PushButton;
        AccessibleName = close ? "Close" : "Minimize";
        TabStop = false;
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = _down = false; Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); _down = true; Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _down = false; Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var red = Color.FromArgb(196, 43, 28);
        var back = !_hover ? Parent?.BackColor ?? _t.Panel
            : _close ? (_down ? ControlPaint.Dark(red, 0.1f) : red)
            : (_down ? _t.KeyEdge : _t.KeyFace);
        e.Graphics.Clear(back);
        TextRenderer.DrawText(e.Graphics, _close ? "" : "", Font, ClientRectangle,
            _hover && _close ? Color.White : _t.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }
}

/// <summary>A guide's steps in a row: numbered circles joined by a line, done ones ticked, the current one green.</summary>
sealed class StepStrip : Control
{
    readonly Theme _t;
    readonly string[] _names;
    int _current;

    public StepStrip(Theme t, string[] names)
    {
        _t = t;
        _names = names;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Font = t.Small;
        Height = S(56);
        AccessibleRole = AccessibleRole.ProgressBar;
    }

    public int Current
    {
        get => _current;
        set { _current = value; AccessibleName = $"Step {value + 1} of {_names.Length}: {_names[value]}"; Invalidate(); }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var n = _names.Length;
        float cell = (float)Width / n, d = S(24), cy = S(18);
        using (var line = new Pen(_t.GroupBorder, Math.Max(1, S(2))))
            g.DrawLine(line, cell / 2, cy, Width - cell / 2, cy);
        using (var done = new Pen(_t.AccentEdge, Math.Max(1, S(2))))
            if (_current > 0) g.DrawLine(done, cell / 2, cy, cell / 2 + cell * _current, cy);
        for (var i = 0; i < n; i++)
        {
            var cx = cell * i + cell / 2;
            var r = new RectangleF(cx - d / 2, cy - d / 2, d, d);
            var (fill, edge, fore) = i < _current ? (_t.AccentEdge, _t.AccentEdge, _t.OnAccent)
                : i == _current ? (_t.Accent, _t.Accent, _t.OnAccent) : (_t.KeyFace, _t.KeyEdge, _t.SubText);
            using (var b = new SolidBrush(fill)) g.FillEllipse(b, r);
            using (var p = new Pen(edge)) g.DrawEllipse(p, r);
            var mark = i < _current ? Glyph.Check : (i + 1).ToString();
            TextRenderer.DrawText(g, mark, i < _current ? new Font(_t.Icons.FontFamily, 10f, FontStyle.Bold) : _t.Strong, Rectangle.Round(r), fore,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, _names[i], i == _current ? _t.Strong : Font, new Rectangle((int)(cx - cell / 2), (int)(cy + d / 2 + S(4)), (int)cell, S(22)),
                i == _current ? _t.Text : _t.SubText, TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }
}

/// <summary>A line of a numbered or bulleted list: the mark, then text that wraps with a hanging indent.</summary>
sealed class ListItem : Panel
{
    readonly Label _mark, _text;
    readonly int _indent;

    public ListItem(string mark, string text, Font font, Color color, int indent)
    {
        _indent = indent;
        _mark = new Label { Text = mark, AutoSize = true, Font = font, ForeColor = color, UseMnemonic = false, Margin = Padding.Empty };
        _text = new Label { Text = text, AutoSize = true, Font = font, ForeColor = color, UseMnemonic = false, Margin = Padding.Empty };
        Controls.AddRange([_mark, _text]);
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        _mark.Location = Point.Empty;
        _text.MaximumSize = new Size(Math.Max(1, Width - _indent), 0);
        _text.Location = new Point(_indent, 0);
        var h = Math.Max(_mark.Height, _text.Height);
        if (Height != h) Height = h;
    }
}

/// <summary>A rounded label with a dot: the state at a glance, in the header.</summary>
sealed class StatusPill : Control
{
    readonly Theme _t;
    Color _back, _fore;

    public StatusPill(Theme t)
    {
        _t = t;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
        Font = t.Strong;
        (_back, _fore) = (t.Accent, t.OnAccent);
    }

    public void Set(Tone tone, string text)
    {
        (_back, _fore) = tone switch
        {
            Tone.Good => (_t.Accent, _t.OnAccent),
            Tone.Bad => (_t.Bad, _t.OnAccent),
            Tone.Busy => (_t.Busy, _t.OnAccent),
            _ => (_t.KeyFace, _t.Text),
        };
        Text = text;
        AccessibleName = text;
        var size = TextRenderer.MeasureText(text, Font);
        Size = new Size(size.Width + S(14) + S(9) + S(8) + S(14), size.Height + S(12));
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? _t.Panel);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var path = Theme.Rounded(new RectangleF(0, 0, Width - 1, Height - 1), (Height - 1) / 2f))
        using (var b = new SolidBrush(_back)) g.FillPath(b, path);
        float dot = S(9);
        using (var b = new SolidBrush(_fore)) g.FillEllipse(b, S(14), (Height - dot) / 2, dot, dot);
        TextRenderer.DrawText(g, Text, Font, new Rectangle(S(14) + (int)dot + S(8), 0, Width, Height), _fore,
            TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }
}

/// <summary>The bar along the window's bottom: cells with a line between, the first taking what's left.</summary>
sealed class StatusBar : Panel
{
    readonly Theme _t;
    readonly List<Label> _cells = [];

    public StatusBar(Theme t)
    {
        _t = t;
        DoubleBuffered = true;
        BackColor = t.StatusBar;
        Height = TextRenderer.MeasureText("Ag", t.Small).Height + S(10);
    }

    public Label Add(string text)
    {
        var l = new Label { Text = text, Font = _t.Small, ForeColor = _t.SoftText, AutoSize = true, UseMnemonic = false, BackColor = _t.StatusBar };
        l.SizeChanged += (_, _) => PerformLayout();
        _cells.Add(l);
        Controls.Add(l);
        return l;
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        var x = Width;
        for (var i = _cells.Count - 1; i >= 1; i--)
        {
            x -= _cells[i].Width + S(28);
            _cells[i].Location = new Point(x + S(14), (Height - _cells[i].Height) / 2 + 1);
        }
        if (_cells.Count > 0)
        {
            _cells[0].MaximumSize = new Size(Math.Max(S(40), x - S(28)), 0);
            _cells[0].Location = new Point(S(14), (Height - _cells[0].Height) / 2 + 1);
        }
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var pen = new Pen(_t.Border);
        e.Graphics.DrawLine(pen, 0, 0, Width, 0);
        foreach (var c in _cells.Skip(1)) e.Graphics.DrawLine(pen, c.Left - S(14), 1, c.Left - S(14), Height);
    }
}

/// <summary>A checklist line: a badge, the thing's name in bold in a column, and how it is. Clicking opens its page.</summary>
sealed class CheckLine : Panel
{
    readonly Theme _t;
    public Badge Badge { get; }
    public Label Title { get; }
    public Label Sub { get; }
    bool _hover;

    public CheckLine(Theme t, string title, Action onClick)
    {
        _t = t;
        DoubleBuffered = true;
        Margin = Padding.Empty;
        Badge = new Badge(t, S(22));
        Title = new Label { Text = title, Font = t.Strong, ForeColor = t.Text, AutoSize = true, UseMnemonic = false };
        Sub = new Label { Font = t.Body, ForeColor = t.SubText, AutoSize = true, UseMnemonic = false };
        Controls.AddRange([Badge, Title, Sub]);
        Cursor = Cursors.Hand;
        AccessibleRole = AccessibleRole.Link;
        foreach (Control c in Controls.Cast<Control>().Append(this))
        {
            c.Cursor = Cursors.Hand;
            if (c != this) c.Click += (_, _) => onClick();
            c.MouseEnter += (_, _) => Hover(true);
            c.MouseLeave += (_, _) => Hover(ClientRectangle.Contains(PointToClient(MousePosition)));
        }
        Click += (_, _) => onClick();
    }

    public void Set(Tone tone, string sub)
    {
        Badge.Set(tone, tone switch { Tone.Good => Glyph.Check, Tone.Bad => Glyph.Cross, _ => Glyph.Info });
        Sub.Text = sub;
        AccessibleName = $"{Title.Text}: {sub}";
        PerformLayout();
    }

    void Hover(bool on)
    {
        if (on == _hover) return;
        _hover = on;
        BackColor = on ? _t.CardHover : Color.Empty;
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        int pad = S(14), col = S(116), gap = S(10);
        var x = pad + Badge.Width + gap;
        var subX = x + col;
        var subW = Math.Max(S(60), Width - subX - pad);
        Sub.MaximumSize = new Size(subW, 0);
        var h = Math.Max(S(34), Math.Max(Title.Height, Sub.PreferredHeight(subW)) + S(10));
        Badge.Location = new Point(pad, (h - Badge.Height) / 2);
        Title.Location = new Point(x, (h - Title.Height) / 2);
        Sub.Location = new Point(subX, (h - Sub.PreferredHeight(subW)) / 2);
        if (Height != h) Height = h;
    }
}

/// <summary>
/// The last messages as a small table: time, what was said, and how it ended. Clicking a line copies its text.
/// </summary>
sealed class RecentTable : Control
{
    readonly Theme _t;
    IReadOnlyList<DictationOutcome> _rows = [];
    int _hover = -1;
    /// <summary>A line with text was clicked: the text.</summary>
    public event Action<string>? Copy;

    public RecentTable(Theme t)
    {
        _t = t;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Font = t.Body;
        AccessibleRole = AccessibleRole.Table;
        AccessibleName = "Recent messages";
        Margin = Padding.Empty;
        Rows = [];
    }

    int LineHeight => TextRenderer.MeasureText("Ag", Font).Height + S(12);

    public IReadOnlyList<DictationOutcome> Rows
    {
        get => _rows;
        set
        {
            _rows = value;
            _hover = -1;
            Height = LineHeight * (1 + Math.Max(1, value.Count)) + 2;
            Invalidate();
        }
    }

    int RowAt(Point p) { var i = p.Y / LineHeight - 1; return i >= 0 && i < _rows.Count ? i : -1; }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var i = RowAt(e.Location);
        Cursor = i >= 0 && _rows[i].Text is not null ? Cursors.Hand : Cursors.Default;
        if (i != _hover) { _hover = i; Invalidate(); }
    }

    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = -1; Invalidate(); }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (RowAt(e.Location) is var i and >= 0 && _rows[i].Text is { } text) Copy?.Invoke(text);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(_t.Panel);
        var lh = LineHeight;
        int timeW = S(90), resultW = S(170), pad = S(12);
        var msgW = Width - timeW - resultW;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var outline = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using (var clip = Theme.Rounded(outline, S(8)))
        {
            g.SetClip(clip);
            using (var head = new SolidBrush(_t.KeyFace)) g.FillRectangle(head, 0, 0, Width, lh);
            if (_hover >= 0) using (var hb = new SolidBrush(_t.CardHover)) g.FillRectangle(hb, 0, lh * (_hover + 1), Width, lh);
            g.ResetClip();
            using var pen = new Pen(_t.GroupBorder);
            g.DrawPath(pen, clip);
            g.SmoothingMode = SmoothingMode.None;
            g.DrawLine(pen, 1, lh, Width - 2, lh);
        }
        const TextFormatFlags f = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
        TextRenderer.DrawText(g, "Time", _t.Strong, new Rectangle(pad, 0, timeW - pad, lh), _t.Text, f);
        TextRenderer.DrawText(g, "Message", _t.Strong, new Rectangle(timeW + pad, 0, msgW - pad, lh), _t.Text, f);
        TextRenderer.DrawText(g, "What happened", _t.Strong, new Rectangle(timeW + msgW + pad, 0, resultW - 2 * pad, lh), _t.Text, f);
        if (_rows.Count == 0)
        {
            TextRenderer.DrawText(g, "Nothing yet: your messages show here after you talk.", Font, new Rectangle(pad, lh, Width - 2 * pad, lh), _t.SubText, f);
            return;
        }
        for (var i = 0; i < _rows.Count; i++)
        {
            var o = _rows[i];
            var y = lh * (i + 1);
            TextRenderer.DrawText(g, o.At.ToString("t"), Font, new Rectangle(pad, y, timeW - pad, lh), _t.SubText, f);
            TextRenderer.DrawText(g, o.Text ?? "—", Font, new Rectangle(timeW + pad, y, msgW - pad, lh), o.Text is null ? _t.SubText : _t.Text, f);
            TextRenderer.DrawText(g, o.Ok ? "Sent" : o.Result, o.Ok ? _t.Strong : Font, new Rectangle(timeW + msgW + pad, y, resultW - 2 * pad, lh), o.Ok ? _t.Good : _t.Bad, f);
        }
    }
}

/// <summary>
/// Rounded, flat buttons in the window's colours, painted over any WinForms Button (those made elsewhere too):
/// a primary one in the accent colour, the rest like key caps.
/// </summary>
static class ButtonSkin
{
    sealed class State { public bool Hover, Down, Primary, KeyFocus; }
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Button, State> States = new();

    public static void Apply(Button b, Theme t, bool primary = false)
    {
        if (States.TryGetValue(b, out var existing)) { existing.Primary = primary; b.Invalidate(); return; }
        var s = new State { Primary = primary };
        States.Add(b, s);
        b.FlatStyle = FlatStyle.Flat;
        b.FlatAppearance.BorderSize = 0;
        b.UseVisualStyleBackColor = false;
        b.Cursor = Cursors.Hand;
        if (primary) b.Font = t.Strong;
        b.Padding = new Padding(S(8), 0, S(8), 0);
        if (b.AutoSize) b.MinimumSize = new Size(0, S(32));
        b.MouseEnter += (_, _) => { s.Hover = true; b.Invalidate(); };
        b.MouseLeave += (_, _) => { s.Hover = false; s.Down = false; b.Invalidate(); };
        b.MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) { s.Down = true; b.Invalidate(); } };
        b.MouseUp += (_, _) => { s.Down = false; b.Invalidate(); };
        // A focus ring only when focus came from the keyboard (Tab), as WinForms' own buttons do.
        b.Enter += (_, _) => { s.KeyFocus = (Control.MouseButtons & MouseButtons.Left) == 0; b.Invalidate(); };
        b.MouseDown += (_, _) => s.KeyFocus = false;
        b.Paint += (_, e) => Paint(b, t, s, e.Graphics);
    }

    /// <summary>Every Button under a control, for buttons made by shared parts.</summary>
    public static void ApplyAll(Control root, Theme t)
    {
        foreach (Control c in root.Controls)
        {
            if (c is Button b) Apply(b, t, States.TryGetValue(b, out var s) && s.Primary);
            ApplyAll(c, t);
        }
    }

    static void Paint(Button b, Theme t, State s, Graphics g)
    {
        g.Clear(b.Parent?.BackColor ?? t.Panel);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var (face, edge, fore) = s.Primary ? (t.Accent, t.AccentEdge, t.OnAccent) : (t.KeyFace, t.KeyEdge, t.Text);
        if (!b.Enabled) (face, fore) = (t.Tab, t.SubText);
        else if (s.Down) face = ControlPaint.Dark(face, 0.05f);
        else if (s.Hover) face = s.Primary ? ControlPaint.Light(face, 0.25f) : edge;
        var r = new RectangleF(0.5f, 0.5f, b.Width - 1.5f, b.Height - 1.5f);
        using (var path = Theme.Rounded(r, S(8)))
        {
            using (var fill = new SolidBrush(face)) g.FillPath(fill, path);
            using (var pen = new Pen(edge)) g.DrawPath(pen, path);
        }
        TextRenderer.DrawText(g, b.Text, s.Primary ? t.Strong : b.Font, b.ClientRectangle, fore,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        if (b.Focused && s.KeyFocus)
        {
            var f = r; f.Inflate(-S(3), -S(3));
            using var fp = Theme.Rounded(f, S(6));
            using var pen = new Pen(fore) { DashStyle = DashStyle.Dot };
            g.DrawPath(pen, fp);
        }
    }
}

/// <summary>A radio button's circle, for option rows that are clicked as a whole.</summary>
sealed class RadioDot : Control
{
    readonly Theme _t;
    bool _on;

    public RadioDot(Theme t)
    {
        _t = t;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
        Size = new Size(S(20), S(20));
    }

    public bool On { get => _on; set { _on = value; Invalidate(); } }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new RectangleF(0.5f, 0.5f, Width - 2, Height - 2);
        if (_on)
        {
            using var b = new SolidBrush(_t.Accent);
            using var k = new SolidBrush(_t.OnAccent);
            g.FillEllipse(b, r);
            var inner = r; inner.Inflate(-S(5), -S(5));
            g.FillEllipse(k, inner);
        }
        else
        {
            using var pen = new Pen(_t.Track, Math.Max(1, S(1)));
            g.DrawEllipse(pen, r);
        }
    }
}

/// <summary>The microphone's loudness, 0 to 100.</summary>
sealed class LevelMeter : Control
{
    readonly Theme _t;
    int _value;

    public LevelMeter(Theme t)
    {
        _t = t;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
        Size = new Size(S(160), S(8));
    }

    public int Value { get => _value; set { var v = Math.Clamp(value, 0, 100); if (v == _value) return; _value = v; Invalidate(); } }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new RectangleF(0, 0, Width - 1, Height - 1);
        using (var path = Theme.Rounded(r, r.Height / 2))
        using (var b = new SolidBrush(_t.NeutralBack)) g.FillPath(b, path);
        if (_value == 0) return;
        var f = r with { Width = Math.Max(r.Height, r.Width * _value / 100f) };
        using (var path = Theme.Rounded(f, f.Height / 2))
        using (var b = new SolidBrush(_t.Accent)) g.FillPath(b, path);
    }
}

/// <summary>
/// A hotkey shown as key caps with a Change button. Change swaps in a box that records the next key
/// combination; Esc or clicking away puts the caps back unchanged.
/// </summary>
sealed class HotkeyEditor : FlowLayoutPanel
{
    readonly KeyCaps _caps;
    readonly KeyBox _box;
    readonly Button _change;
    string? _value;
    bool _cancelling;

    public event Action? CaptureStarted, CaptureEnded, Changed;

    public HotkeyEditor(Theme t, bool allowNone)
    {
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        WrapContents = false;
        Margin = Padding.Empty;
        _caps = new KeyCaps(t) { Margin = new Padding(0, S(1), S(10), 0) };
        _box = new KeyBox(requireModifier: true, allowNone: allowNone) { Width = S(170), Visible = false, Margin = new Padding(0, S(3), S(10), 0), Font = t.Body };
        _change = new Button { Text = "Change", AutoSize = true, Font = t.Body, Margin = Padding.Empty };
        Controls.AddRange([_caps, _box, _change]);
        // Clicking Cancel takes focus from the box first, which already ends the capture.
        _change.MouseDown += (_, _) => _cancelling = Capturing;
        _change.Click += (_, _) => { if (!_cancelling) Begin(); _cancelling = false; };
        // Changed first: it may put the old key back (a clash), and ending the capture saves.
        _box.Captured += () => { _value = _box.Value; Changed?.Invoke(); End(); };
        _box.KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) { e.Handled = e.SuppressKeyPress = true; _change.Focus(); } };
        // Not Leave: switching to another app doesn't leave the box, and the hotkeys stay paused until End.
        _box.LostFocus += (_, _) => End();
    }

    public string? Value { get => _value; set { _value = value; _caps.Keys = value; } }
    public bool Capturing => _box.Visible;

    void Begin()
    {
        if (Capturing) return;
        CaptureStarted?.Invoke();
        _box.Value = _value;
        _caps.Visible = false;
        _box.Visible = true;
        _change.Text = "Cancel";
        _box.Focus();
        _box.Select(_box.TextLength, 0); // a prompt, not text to edit
    }

    void End()
    {
        if (!Capturing) return;
        _caps.Keys = _value;
        _box.Visible = false;
        _caps.Visible = true;
        _change.Text = "Change";
        CaptureEnded?.Invoke();
    }
}
