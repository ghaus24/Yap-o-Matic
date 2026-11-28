using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace YapOMatic;

/// <summary>
/// Colours, fonts and icon glyphs for the main window: a header, folder tabs and group boxes with green
/// headings, in one dark theme (near-black greys and the darker goblin green) whatever Windows is set to.
/// </summary>
sealed class Theme
{
    /// <summary>
    /// Window: behind the tabs. Panel: the header and the open tab's page. Tab: the tabs not open. KeyFace and
    /// KeyEdge: key caps and plain buttons. GroupBorder: a group box's outline. Heading: its title.
    /// SoftText: longer text that isn't a setting's own explanation. CardHover: a row under the mouse.
    /// </summary>
    public Color Window, Panel, Tab, TabText, Card, CardHover, Border, GroupBorder, Text, SubText, SoftText, StatusBar;
    public Color Accent, AccentEdge, OnAccent, Heading, KeyFace, KeyEdge, Track;
    public Color Good, GoodBack, Bad, BadBack, Busy, BusyBack, Neutral, NeutralBack;
    public Font Body, Small, Strong, Legend, Title, Icons, IconsLarge;

    public Theme()
    {
        (Window, Panel, Tab, TabText, StatusBar) = (Rgb(0x0F1113), Rgb(0x181B1E), Rgb(0x16181B), Rgb(0xA9AEB4), Rgb(0x16181B));
        (Card, CardHover, Border, GroupBorder) = (Rgb(0x181B1E), Rgb(0x1A2410), Rgb(0x2A2E33), Rgb(0x2A2E33));
        (Text, SubText, SoftText, Track) = (Rgb(0xECECE8), Rgb(0x8E949A), Rgb(0xA9AEB4), Rgb(0x6E737A));
        // The green of assets/mascot-mono.png, with near-black on it.
        (Accent, AccentEdge, OnAccent, Heading) = (Rgb(0x7AAF01), Rgb(0x5E8A00), Rgb(0x121014), Rgb(0x7AAF01));
        (KeyFace, KeyEdge) = (Rgb(0x24272B), Rgb(0x34383E));
        (Good, GoodBack, Bad, BadBack) = (Rgb(0x8FC41A), Rgb(0x7AAF01), Rgb(255, 153, 164), Rgb(68, 39, 38));
        (Busy, BusyBack, Neutral, NeutralBack) = (Rgb(252, 225, 0), Rgb(67, 53, 25), Rgb(0xA9AEB4), Rgb(0x2A2E33));

        var size = SystemFonts.MessageBoxFont!.SizeInPoints;
        var text = Family("Segoe UI Variable Text", "Segoe UI");
        var display = Family("Segoe UI Variable Display Semibold", "Segoe UI Semibold");
        var small = Family("Segoe UI Variable Small", "Segoe UI");
        Body = new Font(text, size + 1);
        Small = new Font(small, size);
        Strong = new Font(Family("Segoe UI Variable Text Semibold", "Segoe UI Semibold"), size + 1);
        Legend = new Font(display, size + 3);
        Title = new Font(display, size + 11);
        var icons = Family("Segoe Fluent Icons", "Segoe MDL2 Assets");
        Icons = new Font(icons, size + 3);
        IconsLarge = new Font(icons, size + 11);
    }

    static Color Rgb(int r, int g, int b) => Color.FromArgb(r, g, b);
    static Color Rgb(int rgb) => Color.FromArgb(rgb >> 16, (rgb >> 8) & 0xFF, rgb & 0xFF);

    static readonly HashSet<string> Installed =
        new(new InstalledFontCollection().Families.Select(f => f.Name), StringComparer.OrdinalIgnoreCase);

    static string Family(params string[] names) => names.FirstOrDefault(Installed.Contains) ?? SystemFonts.MessageBoxFont!.FontFamily.Name;

    public static GraphicsPath Rounded(RectangleF r, float radius)
    {
        var p = new GraphicsPath();
        var d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        if (d <= 0) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}

/// <summary>Segoe Fluent Icons code points (the same in Segoe MDL2 Assets on Windows 10).</summary>
static class Glyph
{
    public const string Home = "", Mic = "", Headset = "", Game = "", Speech = "",
        Settings = "", Info = "", Keyboard = "", Volume = "", Power = "", Check = "",
        Cross = "", Warning = "", Chevron = "", Folder = "", Copy = "", Download = "",
        Screen = "", Clock = "", Document = "", Puzzle = "", Error = "", Sync = "";
}
