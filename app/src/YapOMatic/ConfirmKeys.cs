using System.ComponentModel;
using System.Runtime.InteropServices;

namespace YapOMatic;

/// <summary>
/// The talk key while the addon's confirm box waits: one press sends it, two quick presses drop it; the cancel
/// key drops it at once. The app presses the addon's send or drop key (Ctrl+Alt+Shift+F8 / F9, OpenChat.lua),
/// which the addon catches wherever WoW's keyboard is and which does nothing when there's no box, so a wrong
/// guess about the box is harmless. Which parts the box still holds is the app's own count: what it delivered
/// in confirm mode (or past the first message of a long one), less what was sent, or all of it once dropped,
/// whether by these keys or by Enter or Esc pressed in WoW (watched with a keyboard hook while a box waits).
/// </summary>
sealed class ConfirmKeys : IDisposable
{
    /// <summary>How long after one press a second still counts as a double press.</summary>
    public const int DoublePressMs = 350;

    const ushort VkF8 = 0x77, VkF9 = 0x78;

    readonly System.Windows.Forms.Timer _wait = new() { Interval = DoublePressMs };
    readonly Func<bool> _wowInFront;
    int _parts;
    bool _editing; // the player's Enter gave the box the keyboard: the next Enter sends, Esc drops
    KeyWatcher? _watch;

    public ConfirmKeys(Func<bool> wowInFront)
    {
        _wowInFront = wowInFront;
        _wait.Tick += (_, _) => { _wait.Stop(); Press(send: true); };
    }

    /// <summary>A confirm box is (most likely) waiting in WoW, so the talk key answers it rather than starting to listen.</summary>
    public bool Pending => _parts > 0;

    /// <summary>
    /// The text reached WoW with this many parts for the box (0: none, it was sent at once). They queue behind
    /// any the box still holds, as the addon queues them.
    /// </summary>
    public void Arm(int parts)
    {
        _wait.Stop();
        _parts += Math.Max(0, parts);
        if (_parts == 0) { Disarm(); return; }
        try { _watch ??= new KeyWatcher(OnUserKey); }
        catch (Win32Exception ex) { Log.Error("Couldn't watch for Enter and Esc in WoW", ex); }
        Log.Info($"Confirm box waiting ({_parts} part{(_parts == 1 ? "" : "s")}): the talk key sends, twice drops");
    }

    /// <summary>The talk key: wait for a second press, which drops; without one, send.</summary>
    public void Talk()
    {
        if (_wait.Enabled) { _wait.Stop(); Press(send: false); }
        else _wait.Start();
    }

    /// <summary>The cancel key: drop at once.</summary>
    public void Drop()
    {
        _wait.Stop();
        Press(send: false);
    }

    void Press(bool send)
    {
        if (!_wowInFront())
        {
            Log.Info($"Talk key: WoW isn't in front, so the confirm box wasn't {(send ? "sent" : "dropped")}");
            return;
        }
        NativeInput.Chord(send ? VkF8 : VkF9, NativeInput.VkControl, NativeInput.VkMenu, NativeInput.VkShift);
        Log.Info(send ? "Talk key: sent the confirm box" : "Talk key twice: dropped the confirm box");
        Answered(send);
    }

    // One part sent (the next shows, if any) or the whole box dropped.
    void Answered(bool sent)
    {
        _parts = sent ? _parts - 1 : 0;
        _editing = false; // the next part waits without the keyboard
        if (_parts <= 0) Disarm();
    }

    void Disarm()
    {
        _parts = 0;
        _editing = false;
        _watch?.Dispose();
        _watch = null;
    }

    // The player's own Enter and Esc in WoW. The box waits without the keyboard: the first Enter hands it over
    // (the addon catches chat opening), the next sends, and Esc drops only once the box has the keyboard; before
    // that Esc is WoW's own. A click into the box, which this can't see, makes the count one Enter behind, so a
    // talk-key press may later answer a box that's gone: harmless, as the addon's keys do nothing then.
    void OnUserKey(int vk)
    {
        if (!Pending || !_wowInFront()) return;
        if (vk == NativeInput.VkReturn)
        {
            if (_editing) Answered(sent: true);
            else _editing = true;
        }
        else if (vk == 0x1B /* Esc */ && _editing) Answered(sent: false);
    }

    public void Dispose()
    {
        _wait.Dispose();
        _watch?.Dispose();
    }

    /// <summary>
    /// Sees the player's own key presses (not ones the app sends) and lets them all through. Like
    /// <see cref="KeyBlocker"/>, made on the UI thread, which has the message loop Windows calls the hook on.
    /// </summary>
    sealed class KeyWatcher : IDisposable
    {
        const int WhKeyboardLl = 13, WmKeyDown = 0x0100, WmSysKeyDown = 0x0104;
        const uint LlkhfInjected = 0x10;

        readonly HookProc _proc; // kept alive: Windows holds only a raw pointer to it
        readonly IntPtr _hook;
        readonly Action<int> _onKey;

        public KeyWatcher(Action<int> onKey)
        {
            _onKey = onKey;
            _proc = OnKey;
            _hook = SetWindowsHookEx(WhKeyboardLl, _proc, GetModuleHandle(null), 0);
            if (_hook == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error(), "Keyboard hook failed");
        }

        IntPtr OnKey(int code, IntPtr message, IntPtr data)
        {
            if (code >= 0 && (message == WmKeyDown || message == WmSysKeyDown)
                && ((uint)Marshal.ReadInt32(data, 8) & LlkhfInjected) == 0) // KBDLLHOOKSTRUCT.flags
            {
                var vk = Marshal.ReadInt32(data, 0); // KBDLLHOOKSTRUCT.vkCode
                try { _onKey(vk); } catch (Exception ex) { Log.Error("Key watch failed", ex); }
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
}
