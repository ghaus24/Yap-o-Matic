namespace YapOMatic;

/// <summary>
/// The icons in Icons/, built from the artwork in assets/ by scripts/make-icons.cs and embedded in the exe.
/// </summary>
static class AppIcons
{
    /// <summary>The app's own icon, every size, for window title bars and the taskbar.</summary>
    public static Icon App() { using var s = Resource("YapOMatic.ico"); return new Icon(s); }

    /// <summary>A tray goblin (gray, green, orange or red) at the size the notification area draws.</summary>
    public static Icon Tray(string colour) { using var s = Resource($"tray-{colour}.ico"); return new Icon(s, SystemInformation.SmallIconSize); }

    /// <summary>The goblin over the wordmark, for the main window's header: trimmed to its shape, transparent around it.</summary>
    public static Image Combo() { using var s = Resource("combo.png"); return new Bitmap(Image.FromStream(s)); }

    static Stream Resource(string name) =>
        typeof(AppIcons).Assembly.GetManifestResourceStream($"Icons.{name}")
            ?? throw new InvalidOperationException($"Icons/{name} is not embedded.");
}

/// <summary>A picture, drawn smoothly and as big as fits in the control, keeping its proportions.</summary>
sealed class ArtBox : Control
{
    readonly Image _logo;

    /// <summary>Height over width of the picture, to size the control to it.</summary>
    public float Aspect => (float)_logo.Height / _logo.Width;

    public ArtBox(Image art)
    {
        _logo = art;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        TabStop = false;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
        e.Graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
        float scale = Math.Min((float)Width / _logo.Width, (float)Height / _logo.Height);
        float w = _logo.Width * scale, h = _logo.Height * scale;
        e.Graphics.DrawImage(_logo, (Width - w) / 2, (Height - h) / 2, w, h);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _logo.Dispose();
        base.Dispose(disposing);
    }
}
