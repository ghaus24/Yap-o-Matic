using System.Runtime.InteropServices;
using System.Text;

namespace YapOMatic;

/// <summary>SendInput keystrokes and foreground-window lookup.</summary>
static class NativeInput
{
    public const ushort VkReturn = 0x0D, VkShift = 0x10, VkControl = 0x11, VkMenu = 0x12, VkV = 0x56;

    public static void KeyDown(ushort vk) => Send(vk, up: false);
    public static void KeyUp(ushort vk) => Send(vk, up: true);

    public static void Tap(ushort vk)
    {
        KeyDown(vk);
        KeyUp(vk);
    }

    /// <summary>
    /// Holds the modifiers, taps the key, and lets go of the modifiers in reverse order, also when sending
    /// fails part way: a modifier left down would turn the player's next keys into shortcuts.
    /// </summary>
    public static void Chord(ushort vk, params ushort[] modifiers)
    {
        var held = new Stack<ushort>();
        try
        {
            foreach (var m in modifiers)
            {
                KeyDown(m);
                held.Push(m);
            }
            Tap(vk);
        }
        finally
        {
            while (held.TryPop(out var m)) KeyUp(m);
        }
    }

    static void Send(ushort vk, bool up)
    {
        var input = new INPUT
        {
            type = 1, // INPUT_KEYBOARD
            ki = new KEYBDINPUT
            {
                wVk = vk,
                // Games often read scan codes, so send both.
                wScan = (ushort)MapVirtualKey(vk, 0),
                dwFlags = (up ? 0x0002u : 0u) | (IsExtended(vk) ? 0x0001u : 0u),
            },
        };
        if (SendInput(1, [input], Marshal.SizeOf<INPUT>()) != 1)
            throw new InvalidOperationException($"SendInput failed (error {Marshal.GetLastWin32Error()}). " +
                                                "Windows blocks input into apps running as administrator unless this app is too.");
    }

    static bool IsExtended(ushort vk) => vk is >= 0x21 and <= 0x2E; // arrows, Home/End, Insert/Delete, PageUp/Down

    public static IntPtr ForegroundWindow() => GetForegroundWindow();

    /// <summary>A window's inside (no frame or title bar) in screen coordinates; null if it's gone or minimised.</summary>
    public static Rectangle? ClientArea(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || !IsWindow(hwnd) || IsIconic(hwnd) || !GetClientRect(hwnd, out var r)) return null;
        var origin = new POINT();
        if (!ClientToScreen(hwnd, ref origin)) return null;
        return r.Right > 0 && r.Bottom > 0 ? new Rectangle(origin.X, origin.Y, r.Right, r.Bottom) : null;
    }

    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr hwnd, ref POINT point);

    /// <summary>
    /// Waits until the window's thread handles a message; false if it didn't within the timeout or is gone.
    /// Blocks the calling thread, so don't call it on the UI thread.
    /// </summary>
    public static bool Responds(IntPtr hwnd, int timeoutMs) =>
        SendMessageTimeout(hwnd, 0 /* WM_NULL */, IntPtr.Zero, IntPtr.Zero, 0 /* SMTO_NORMAL */, (uint)timeoutMs, out _) != IntPtr.Zero;

    /// <summary>Full exe path of the foreground window's process, or null.</summary>
    public static string? ForegroundProcessPath()
    {
        var hwnd = GetForegroundWindow();
        if (hwnd == IntPtr.Zero) return null;
        GetWindowThreadProcessId(hwnd, out var pid);
        return ProcessPath(pid);
    }

    /// <summary>Full exe path of that process, or null (gone, or not ours to ask about).</summary>
    public static string? ProcessPath(uint pid)
    {
        var handle = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, pid);
        if (handle == IntPtr.Zero) return null;
        try
        {
            var sb = new StringBuilder(1024);
            var size = sb.Capacity;
            return QueryFullProcessImageName(handle, 0, sb, ref size) ? sb.ToString() : null;
        }
        finally
        {
            CloseHandle(handle);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct INPUT
    {
        public uint type;
        public KEYBDINPUT ki;
        // INPUT is a union sized by MOUSEINPUT (the largest member); pad so Marshal.SizeOf matches.
        readonly long _pad1;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct KEYBDINPUT
    {
        public ushort wVk;
        public ushort wScan;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [DllImport("user32.dll", SetLastError = true)]
    static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

    [DllImport("user32.dll")]
    static extern uint MapVirtualKey(uint uCode, uint uMapType);

    [DllImport("user32.dll")]
    static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", SetLastError = true)]
    static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam, uint flags, uint timeout, out IntPtr result);

    [DllImport("user32.dll")]
    static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool QueryFullProcessImageName(IntPtr process, uint flags, StringBuilder exeName, ref int size);

    [DllImport("kernel32.dll")]
    static extern bool CloseHandle(IntPtr handle);
}
