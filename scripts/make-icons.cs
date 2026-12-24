// Builds the app's and the addon's icon files from the artwork in assets/.
// Run from anywhere in the repo after changing the artwork, and commit what it writes:
//
//   dotnet run scripts/make-icons.cs
//
//   assets/mascot-mono.png -> app/src/YapOMatic/Icons/tray-{gray,green,orange,red}.ico (tray states)
//   assets/mascot.png      -> app/src/YapOMatic/Icons/YapOMatic.ico (exe, taskbar, Alt+Tab)
//                             addon/YapOMatic/Icon.tga (WoW's AddOns list, and the addon's boxes)
//   (drawn)                -> addon/YapOMatic/Round.tga (a white disc: the corners of the addon's rounded boxes)
//   assets/combo-logo-mascot.png -> app/src/YapOMatic/Icons/combo.png (the main window's header)
//                                   assets/combo-square.png (1024 square, for listings that crop to a square,
//                                   such as CurseForge's project logo)
//
// The mascot is the goblin; logo.png is the name on a sign (the wordmark), combo-logo-mascot.png the two
// together.
//
// The tray goblin's ears are tucked in toward the head: it's wider than tall because of them, and at
// 16 px it then fills the height as well as the width. The full-colour mascot is used as drawn.
// Pass a folder to also write PNG previews of every size there.
#:property TargetFramework=net10.0-windows
#:property UseWindowsForms=true
#:property PublishAot=false

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

var root = Directory.GetCurrentDirectory();
while (!Directory.Exists(Path.Combine(root, "assets")) || !Directory.Exists(Path.Combine(root, "addon")))
    root = Path.GetDirectoryName(root) ?? throw new Exception("Run this inside the Yap-o-Matic repo.");
var assets = Path.Combine(root, "assets");
var icons = Path.Combine(root, "app", "src", "YapOMatic", "Icons");
Directory.CreateDirectory(icons);
var preview = args.Length > 0 ? Directory.CreateDirectory(args[0]).FullName : null;

// The tray draws 16 px at 100% scaling, 24 at 150%, 32 at 200%; the in-between sizes cover 125% and 175%.
int[] traySizes = [16, 20, 24, 32, 40, 48, 64];
// The tray: mascot-mono (green, black line art, transparent background) with its ears tucked in by 11%
// of the canvas, so the goblin is about as tall as wide and fills the square, and a thin outline so
// as much of the 16 px as possible is green. Recoloured for each state.
var trayGoblin = Img.Sticker(Img.TuckLimeEars(Img.Load(Path.Combine(assets, "mascot-mono.png")), fraction: 0.11), outline: 0.008);
var trayArea = Img.SquareBounds(trayGoblin);
foreach (var (name, colour) in new[] {
    ("gray", Color.FromArgb(160, 167, 177)), ("green", Color.FromArgb(157, 247, 2)), ("orange", Color.FromArgb(251, 146, 1)), ("red", Color.FromArgb(247, 20, 20)) })
{
    var s = Img.Recolour(trayGoblin, colour);
    Img.WriteIco(Path.Combine(icons, $"tray-{name}.ico"), [.. traySizes.Select(n => Img.Scale(s, trayArea, n))], preview, $"tray-{name}");
}

// Everywhere else (the exe, WoW's AddOns list): the full-colour mascot (transparent background) as drawn,
// ears and all, cropped to a square around it.
var mascot = Img.Load(Path.Combine(assets, "mascot.png"));
var mascotArea = Img.SquareBounds(mascot);
Img.WriteIco(Path.Combine(icons, "YapOMatic.ico"), [.. new[] { 16, 20, 24, 32, 40, 48, 64, 96, 128, 256 }.Select(n => Img.Scale(mascot, mascotArea, n))], preview, "app");
Img.WriteTga(Path.Combine(root, "addon", "YapOMatic", "Icon.tga"), Img.Scale(mascot, mascotArea, 64));
// WoW has no rounded rectangles: the addon draws each corner as a quarter of this disc, tinted.
using (var disc = new Bitmap(64, 64, PixelFormat.Format32bppArgb))
{
    using (var g = Graphics.FromImage(disc))
    {
        g.Clear(Color.Transparent);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.FillEllipse(Brushes.White, 0, 0, 64, 64);
    }
    Img.WriteTga(Path.Combine(root, "addon", "YapOMatic", "Round.tga"), disc);
}
// The main window's header: the goblin over the wordmark, big enough for 200% scaling, and trimmed to its
// own shape so the window can lay it out without empty bands.
var combo = Img.Load(Path.Combine(assets, "combo-logo-mascot.png"));
Img.Trim(Img.Scale(combo, Img.SquareBounds(combo), 640)).Save(Path.Combine(icons, "combo.png"), ImageFormat.Png);
// For listings that crop to a square (CurseForge's project logo): the combo is wider than tall, so a square
// cut from it loses the ends of the sign. This square holds all of it, with a little room around, and is
// transparent above and below.
var comboSquare = Img.SquareBounds(combo);
comboSquare.Inflate(comboSquare.Width / 25, comboSquare.Width / 25);
Img.Scale(combo, comboSquare, 1024).Save(Path.Combine(assets, "combo-square.png"), ImageFormat.Png);

if (preview is not null) Img.Scale(mascot, mascotArea, 512).Save(Path.Combine(preview, "mascot.png"), ImageFormat.Png);
Console.WriteLine($"Wrote {icons}, addon/YapOMatic/Icon.tga and Round.tga, assets/combo-square.png" + (preview is null ? "" : $"; previews in {preview}"));
static class Img
{
    /// <summary>mascot-mono's green (called lime here: it's what gets recoloured), and the dark of its lines.</summary>
    public static readonly Color Lime = Color.FromArgb(122, 175, 1), Dark = Color.FromArgb(13, 16, 24);

    static bool IsLime(int p) => ((p >> 8) & 255) >= 128;

    /// <summary>
    /// Moves the ears of a lime logo with black line art on a transparent background toward the middle
    /// by <paramref name="fraction"/> of the width, behind the rest. The ears are the big lime shapes
    /// reaching furthest left and right; each black line and stray speck goes with whichever big
    /// shape is nearest, so an ear takes its own outline along.
    /// </summary>
    public static Bitmap TuckLimeEars(Bitmap b, double fraction)
    {
        int w = b.Width, h = b.Height, by = (int)Math.Round(w * fraction);
        var px = Pixels(b);
        bool Opaque(int i) => (px[i] >>> 24) > 128;
        var label = new int[px.Length];
        var spans = new List<(int MinX, int MaxX, int Size)> { default };
        for (int i = 0; i < px.Length; i++)
        {
            if (!Opaque(i) || !IsLime(px[i]) || label[i] != 0) continue;
            int id = spans.Count, minX = w, maxX = -1, size = 0;
            var stack = new Stack<int>();
            stack.Push(i);
            while (stack.Count > 0)
            {
                int j = stack.Pop();
                if (!Opaque(j) || !IsLime(px[j]) || label[j] != 0) continue;
                label[j] = id; size++;
                int x = j % w;
                minX = Math.Min(minX, x); maxX = Math.Max(maxX, x);
                if (x > 0) stack.Push(j - 1);
                if (x < w - 1) stack.Push(j + 1);
                if (j >= w) stack.Push(j - w);
                if (j < px.Length - w) stack.Push(j + w);
            }
            spans.Add((minX, maxX, size));
        }
        // Only real shapes: the art's anti-aliased edge leaves hundreds of lime specks.
        bool Big(int k) => k > 0 && spans[k].Size >= px.Length / 1000;
        var ids = Enumerable.Range(1, spans.Count - 1).Where(Big).ToList();
        int left = ids.MinBy(k => spans[k].MinX), right = ids.MaxBy(k => spans[k].MaxX);

        var nearLeft = Distance(w, h, i => label[i] == left);
        var nearRight = Distance(w, h, i => label[i] == right);
        var nearRest = Distance(w, h, i => Big(label[i]) && label[i] != left && label[i] != right);
        int Side(int i) =>
            (px[i] >>> 24) == 0 ? 0 :
            label[i] == left ? -1 : label[i] == right ? 1 :
            Big(label[i]) ? 0 :
            nearLeft[i] < nearRest[i] && nearLeft[i] <= nearRight[i] ? -1 :
            nearRight[i] < nearRest[i] ? 1 : 0;

        var side = new int[px.Length];
        var outp = new int[px.Length];
        for (int i = 0; i < px.Length; i++) { side[i] = Side(i); if (side[i] == 0) outp[i] = px[i]; }
        for (int i = 0; i < px.Length; i++)
        {
            if (side[i] == 0) continue;
            int j = i - side[i] * by;
            if ((outp[j] >>> 24) == 0) outp[j] = px[i];
        }
        SetPixels(b, outp);
        return b;
    }

    /// <summary>A copy with the lime turned into <paramref name="to"/>, shades kept; the dark parts stay dark.</summary>
    public static Bitmap Recolour(Bitmap b, Color to)
    {
        var px = Pixels(b);
        for (int i = 0; i < px.Length; i++)
        {
            if (px[i] == 0) continue;
            double t = Math.Clamp((((px[i] >> 8) & 255) - Dark.G) / (double)(Lime.G - Dark.G), 0, 1);
            int Mix(int dark, int light) => (int)Math.Round(dark + t * (light - dark));
            px[i] = (int)(px[i] & 0xFF000000) | (Mix(Dark.R, to.R) << 16) | (Mix(Dark.G, to.G) << 8) | Mix(Dark.B, to.B);
        }
        var copy = new Bitmap(b.Width, b.Height, PixelFormat.Format32bppArgb);
        SetPixels(copy, px);
        return copy;
    }

    /// <summary>Chamfer distance, in pixels times 3, from the nearest pixel where <paramref name="from"/> holds.</summary>
    static int[] Distance(int w, int h, Func<int, bool> from)
    {
        var dist = new int[w * h];
        for (int i = 0; i < dist.Length; i++) dist[i] = from(i) ? 0 : int.MaxValue / 2;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = y * w + x, d = dist[i];
                if (x > 0) d = Math.Min(d, dist[i - 1] + 3);
                if (y > 0) d = Math.Min(d, dist[i - w] + 3);
                if (x > 0 && y > 0) d = Math.Min(d, dist[i - w - 1] + 4);
                if (x < w - 1 && y > 0) d = Math.Min(d, dist[i - w + 1] + 4);
                dist[i] = d;
            }
        for (int y = h - 1; y >= 0; y--)
            for (int x = w - 1; x >= 0; x--)
            {
                int i = y * w + x, d = dist[i];
                if (x < w - 1) d = Math.Min(d, dist[i + 1] + 3);
                if (y < h - 1) d = Math.Min(d, dist[i + w] + 3);
                if (x < w - 1 && y < h - 1) d = Math.Min(d, dist[i + w + 1] + 4);
                if (x > 0 && y < h - 1) d = Math.Min(d, dist[i + w - 1] + 4);
                dist[i] = d;
            }
        return dist;
    }

    public static Bitmap Load(string path)
    {
        using var src = new Bitmap(path);
        var bmp = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp)) g.DrawImage(src, 0, 0, src.Width, src.Height);
        return bmp;
    }

    static int[] Pixels(Bitmap b)
    {
        var d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var px = new int[b.Width * b.Height];
        Marshal.Copy(d.Scan0, px, 0, px.Length);
        b.UnlockBits(d);
        return px;
    }

    static void SetPixels(Bitmap b, int[] px)
    {
        var d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        Marshal.Copy(px, 0, d.Scan0, px.Length);
        b.UnlockBits(d);
    }



    /// <summary>
    /// Cuts a light logo out of its dark square, keeping a dark outline <paramref name="outline"/> of
    /// the width thick around the light parts. Dark areas inside that outline (the face's lines, the
    /// gaps between ear and headset) keep their colour; only the background outside it goes.
    /// </summary>
    public static Bitmap Sticker(Bitmap b, double outline)
    {
        int w = b.Width, h = b.Height;
        var px = Pixels(b);
        var dist = Distance(w, h, i => IsLime(px[i]));
        int limit = (int)Math.Round(w * outline * 3);
        // Outside: background reachable from the border without crossing into the outline.
        var outside = new bool[px.Length];
        var stack = new Stack<int>();
        for (int x = 0; x < w; x++) { stack.Push(x); stack.Push((h - 1) * w + x); }
        for (int y = 0; y < h; y++) { stack.Push(y * w); stack.Push(y * w + w - 1); }
        while (stack.Count > 0)
        {
            int i = stack.Pop();
            if (outside[i] || dist[i] <= limit) continue;
            outside[i] = true;
            int x = i % w;
            if (x > 0) stack.Push(i - 1);
            if (x < w - 1) stack.Push(i + 1);
            if (i >= w) stack.Push(i - w);
            if (i < px.Length - w) stack.Push(i + w);
        }
        for (int i = 0; i < px.Length; i++) px[i] = outside[i] ? 0 : px[i] | unchecked((int)0xFF000000);
        SetPixels(b, px);
        return b;
    }

    /// <summary>A copy cut down to the smallest rectangle that holds every visible pixel.</summary>
    public static Bitmap Trim(Bitmap b)
    {
        var px = Pixels(b);
        int minX = b.Width, minY = b.Height, maxX = -1, maxY = -1;
        for (int y = 0; y < b.Height; y++)
            for (int x = 0; x < b.Width; x++)
                if ((px[y * b.Width + x] >>> 24) > 16)
                {
                    minX = Math.Min(minX, x); maxX = Math.Max(maxX, x);
                    minY = Math.Min(minY, y); maxY = Math.Max(maxY, y);
                }
        var area = new Rectangle(minX, minY, maxX - minX + 1, maxY - minY + 1);
        var o = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(o)) { g.CompositingMode = CompositingMode.SourceCopy; g.DrawImage(b, new Rectangle(0, 0, area.Width, area.Height), area, GraphicsUnit.Pixel); }
        return o;
    }

    /// <summary>The smallest square, centred on the artwork, that holds every visible pixel.</summary>
    public static Rectangle SquareBounds(Bitmap b)
    {
        var px = Pixels(b);
        int minX = b.Width, minY = b.Height, maxX = -1, maxY = -1;
        for (int y = 0; y < b.Height; y++)
            for (int x = 0; x < b.Width; x++)
                if ((px[y * b.Width + x] >>> 24) > 16)
                {
                    minX = Math.Min(minX, x); maxX = Math.Max(maxX, x);
                    minY = Math.Min(minY, y); maxY = Math.Max(maxY, y);
                }
        int side = Math.Max(maxX - minX, maxY - minY) + 1;
        return new Rectangle((minX + maxX + 1 - side) / 2, (minY + maxY + 1 - side) / 2, side, side);
    }

    /// <summary>Scales a square area of the source to size x size, filtering premultiplied pixels so edges don't darken.</summary>
    public static Bitmap Scale(Bitmap src, Rectangle area, int size)
    {
        var cur = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(cur)) g.DrawImage(src, new Rectangle(0, 0, area.Width, area.Height), area, GraphicsUnit.Pixel);
        // Halve first: one big GDI+ bicubic step skips source pixels and leaves small icons jagged.
        while (cur.Width / 2 >= size * 2)
        {
            var half = new Bitmap(cur.Width / 2, cur.Height / 2, PixelFormat.Format32bppPArgb);
            Draw(cur, half);
            cur.Dispose();
            cur = half;
        }
        var outp = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
        Draw(cur, outp);
        cur.Dispose();
        var argb = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(argb)) { g.CompositingMode = CompositingMode.SourceCopy; g.DrawImage(outp, 0, 0, size, size); }
        outp.Dispose();
        return argb;
    }

    static void Draw(Bitmap from, Bitmap to)
    {
        using var g = Graphics.FromImage(to);
        g.CompositingMode = CompositingMode.SourceCopy;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        using var wrap = new ImageAttributes();
        wrap.SetWrapMode(WrapMode.TileFlipXY);
        g.DrawImage(from, new Rectangle(0, 0, to.Width, to.Height), 0, 0, from.Width, from.Height, GraphicsUnit.Pixel, wrap);
    }

    /// <summary>Writes an .ico: 32-bit DIB frames below 256 px (every loader reads those), PNG at 256.</summary>
    public static void WriteIco(string path, Bitmap[] frames, string? preview, string previewName)
    {
        var data = frames.Select(f => f.Width >= 256 ? Png(f) : Dib(f)).ToArray();
        using (var o = new BinaryWriter(File.Create(path)))
        {
            o.Write((short)0); o.Write((short)1); o.Write((short)frames.Length);
            int offset = 6 + 16 * frames.Length;
            for (int i = 0; i < frames.Length; i++)
            {
                int s = frames[i].Width;
                o.Write((byte)(s >= 256 ? 0 : s)); o.Write((byte)(s >= 256 ? 0 : s));
                o.Write((byte)0); o.Write((byte)0);
                o.Write((short)1); o.Write((short)32);
                o.Write(data[i].Length); o.Write(offset);
                offset += data[i].Length;
            }
            foreach (var d in data) o.Write(d);
        }
        if (preview is not null)
            foreach (var f in frames) f.Save(Path.Combine(preview, $"{previewName}-{f.Width}.png"), ImageFormat.Png);
    }

    static byte[] Png(Bitmap b) { using var m = new MemoryStream(); b.Save(m, ImageFormat.Png); return m.ToArray(); }

    static byte[] Dib(Bitmap b)
    {
        int s = b.Width, maskRow = (s + 31) / 32 * 4;
        var px = Pixels(b);
        using var m = new MemoryStream();
        using var o = new BinaryWriter(m);
        o.Write(40); o.Write(s); o.Write(s * 2); o.Write((short)1); o.Write((short)32);
        o.Write(0); o.Write(s * s * 4 + maskRow * s); o.Write(0); o.Write(0); o.Write(0); o.Write(0);
        for (int y = s - 1; y >= 0; y--) for (int x = 0; x < s; x++) o.Write(px[y * s + x]);
        o.Write(new byte[maskRow * s]); // AND mask unused: the alpha channel decides
        o.Flush();
        return m.ToArray();
    }

    /// <summary>Writes an uncompressed 32-bit, top-left-origin TGA, a format WoW loads for addon textures.</summary>
    public static void WriteTga(string path, Bitmap b)
    {
        var px = Pixels(b);
        using var o = new BinaryWriter(File.Create(path));
        o.Write(new byte[] { 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, 0, 0 });
        o.Write((short)b.Width); o.Write((short)b.Height);
        o.Write((byte)32); o.Write((byte)0x28);
        foreach (var p in px) o.Write(p);
    }
}
