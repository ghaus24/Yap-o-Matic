using System.ComponentModel;
using System.Runtime.InteropServices;

namespace YapOMatic;

/// <summary>
/// While alive, drops the user's real key presses so they don't land in the chat box we're
/// typing into (holding W while dictating typed "wwww/yap …"). Releases pass, so a key let go
/// meanwhile isn't left held in the game; keys we send ourselves (marked injected) pass too.
/// Must be created on a thread with a message loop (the UI thread): Windows calls the hook there.
/// </summary>
sealed class KeyBlocker : IDisposable
{
    const int WhKeyboardLl = 13, WmKeyDown = 0x0100, WmSysKeyDown = 0x0104;
    const uint LlkhfInjected = 0x10;

    readonly HookProc _proc; // kept alive: Windows holds only a raw pointer to it
    readonly IntPtr _hook;
    public int Dropped { get; private set; }

    public KeyBlocker()
    {
        _proc = OnKey;
        _hook = SetWindowsHookEx(WhKeyboardLl, _proc, GetModuleHandle(null), 0);
        if (_hook == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error(), "Keyboard hook failed");
    }

    IntPtr OnKey(int code, IntPtr message, IntPtr data)
    {
        if (code >= 0 && (message == WmKeyDown || message == WmSysKeyDown))
        {
            var flags = (uint)Marshal.ReadInt32(data, 8); // KBDLLHOOKSTRUCT.flags
            if ((flags & LlkhfInjected) == 0) { Dropped++; return 1; }
        }
        return CallNextHookEx(_hook, code, message, data);
    }

    public void Dispose() => UnhookWindowsHookEx(_hook);

    delegate IntPtr HookProc(int code, IntPtr message, IntPtr data);

    [DllImport("user32.dll", SetLastError = true)]
    static extern IntPtr SetWindowsHookEx(int idHook, HookProc fn, IntPtr module, uint threadId);

    [DllImport("user32.dll")]
    static extern bool UnhookWindowsHookEx(IntPtr hook);

    [DllImport("user32.dll")]
    static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr GetModuleHandle(string? name);
}
