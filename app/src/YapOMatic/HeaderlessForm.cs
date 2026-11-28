using System.Runtime.InteropServices;
using static YapOMatic.Ui;

namespace YapOMatic;

/// <summary>
/// A window without Windows' title bar: its own header is the top of the window. Windows keeps the frame (shadow,
/// rounded corners, snapping, Alt+Space, the minimise animation); the client area takes the title bar's place
/// (WM_NCCALCSIZE), and the header answers as the caption (drag, snap, right-click menu) with its top few pixels
/// as the top edge when the window can be resized (WM_NCHITTEST). Shared by the main window and the setup guide.
/// </summary>
abstract class HeaderlessForm : Form
{
    protected readonly Theme _t = new();
    Panel? _header;

    /// <summary>
    /// Makes <paramref name="header"/> the title bar: our own minimise (if <paramref name="minimize"/>) and close
    /// in its top right corner, and everything else in it lets the mouse through to the window.
    /// </summary>
    protected void UseAsTitleBar(Panel header, bool minimize = true)
    {
        _header = header;
        var close = new CaptionButton(_t, close: true);
        close.Click += (_, _) => Close();
        var keep = new HashSet<Control> { close };
        header.Controls.Add(close);
        CaptionButton? min = null;
        if (minimize)
        {
            min = new CaptionButton(_t, close: false);
            min.Click += (_, _) => WindowState = FormWindowState.Minimized;
            header.Controls.Add(min);
            keep.Add(min);
        }
        void Place()
        {
            close.Location = new Point(header.ClientSize.Width - close.Width, 0);
            min?.Location = new Point(close.Left - min.Width, 0);
            close.BringToFront();
            min?.BringToFront();
        }
        header.Resize += (_, _) => Place();
        Place();
        ClickThrough.Apply(header, keep);
    }

    /// <summary>The frame's size around the client area, as it really is without a title bar.</summary>
    protected Size Frame => Size - ClientSize;

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        TitleBar(Handle, _t.Panel, _t.Text, _t.Border); // the border's colour, and dark if anything shows
        SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0004 | 0x0020); // NOSIZE|NOMOVE|NOZORDER|FRAMECHANGED: recalc the frame now
    }

    protected override void WndProc(ref Message m)
    {
        const int WM_NCCALCSIZE = 0x0083, WM_NCHITTEST = 0x0084, HTCLIENT = 1, HTCAPTION = 2, HTTOP = 12;
        if (m.Msg == WM_NCCALCSIZE && m.WParam != IntPtr.Zero)
        {
            // Let Windows size the frame, then give the title bar's height back to the client area. Maximized,
            // the frame hangs off the screen's edge, so keep its thickness at the top as well.
            var top = Marshal.ReadInt32(m.LParam, 4);
            base.WndProc(ref m);
            var frame = WindowState == FormWindowState.Maximized ? SystemInformation.FrameBorderSize.Height + SystemInformation.BorderSize.Height : 0;
            Marshal.WriteInt32(m.LParam, 4, top + frame);
            m.Result = IntPtr.Zero;
            return;
        }
        base.WndProc(ref m);
        if (m.Msg == WM_NCHITTEST && m.Result == HTCLIENT && _header is not null)
        {
            long lp = m.LParam.ToInt64();
            var p = PointToClient(new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF)));
            var resizable = FormBorderStyle is FormBorderStyle.Sizable or FormBorderStyle.SizableToolWindow;
            if (resizable && p.Y < S(5) && WindowState == FormWindowState.Normal) m.Result = HTTOP;
            else if (p.Y < _header.Bottom) m.Result = HTCAPTION;
        }
    }

    [DllImport("user32.dll")]
    static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
}
