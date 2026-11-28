using System.Runtime.InteropServices;
using YapOMatic.Core;

namespace YapOMatic;

/// <summary>Hidden message-only window that owns global hotkeys (RegisterHotKey).</summary>
sealed class HotkeyWindow : NativeWindow, IDisposable
{
    const int WmHotkey = 0x0312;
    const uint ModNoRepeat = 0x4000;
    readonly List<int> _registered = [];

    public event Action<int>? Pressed;

    public HotkeyWindow()
    {
        CreateHandle(new CreateParams { Parent = new IntPtr(-3) }); // HWND_MESSAGE
    }

    /// <summary>Registers a hotkey; returns false if another app already owns it.</summary>
    public bool Register(int id, HotkeyBinding binding)
    {
        if (!RegisterHotKey(Handle, id, binding.Modifiers | ModNoRepeat, binding.VirtualKey))
            return false;
        _registered.Add(id);
        return true;
    }

    public void UnregisterAll()
    {
        foreach (var id in _registered) UnregisterHotKey(Handle, id);
        _registered.Clear();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmHotkey)
            Pressed?.Invoke(m.WParam.ToInt32());
        base.WndProc(ref m);
    }

    public void Dispose()
    {
        UnregisterAll();
        DestroyHandle();
    }

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool UnregisterHotKey(IntPtr hWnd, int id);
}
