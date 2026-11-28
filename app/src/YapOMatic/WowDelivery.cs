using Microsoft.Win32;
using YapOMatic.Core;

namespace YapOMatic;

public enum DeliveryResult { Sent, NotInstalled, NotInFront }

/// <summary>
/// Finds WoW: Forever and types "/yap …" lines into it: opens chat (the addon's open-chat key, else
/// Enter), pastes the line from the clipboard, and presses Enter.
/// </summary>
sealed class WowDelivery(DictationSettings settings)
{
    // shortcut: fixed gaps sized for WoW at ≥20 FPS; make configurable if keys get dropped at very low FPS.
    const int KeyGapMs = 60;

    // WoW reads the clipboard in the frame that handles Ctrl+V, which can come long after the keys: at low FPS, or
    // in a stutter (often right after transcription). Changing the clipboard sooner made it paste the old clipboard.
    // So each line stays on it at least this long, and until WoW's window has answered since (a stalled game doesn't).
    const int LineHoldMs = 500, RestoreAfterMs = 1000, AnswerTimeoutMs = 5000;

    Task _restoring = Task.CompletedTask;

    WowInstall? _install;
    (string Signature, string? Saved)? _openKey; // the addon's saved key, re-read when WoW rewrites it
    string? _openingLogged;

    public WowInstall? Install => _install ??= Locate();

    WowInstall? Locate()
    {
        var found = WowInstall.Detect(Candidates(), settings.WowProductCode);
        Log.Info(found is null
            ? $"WoW product '{settings.WowProductCode}' not found"
            : $"Found WoW {found.Version ?? "?"} at {found.ExePath}");
        return found;
    }

    IEnumerable<string?> Candidates()
    {
        yield return settings.WowPath;
        // InstallPath is the last-launched flavor folder (Detect handles that); InstallLocation is the root.
        yield return Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Blizzard Entertainment\World of Warcraft", "InstallPath", null) as string;
        yield return Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\World of Warcraft", "InstallLocation", null) as string;
        foreach (var dir in WowInstall.CommonLocations()) yield return dir;
    }

    /// <summary>Call after settings change or when the game moved.</summary>
    public void Forget() => _install = null;

    /// <summary>How chat is opened for the next dictation, from the addon's saved data and the Discord key.</summary>
    (ChatOpening How, OpenChatKey? Key) Opening(WowInstall install)
    {
        var (how, key, why) = (ChatOpening.Enter, (OpenChatKey?)null, "");
        try
        {
            var signature = AddonNames.Signature(install.FlavorDirectory);
            if (_openKey?.Signature != signature) _openKey = (signature, OpenChatKey.Read(install.FlavorDirectory));
            uint? discordKey = null;
            try { discordKey = HotkeyBinding.Parse(settings.DiscordKey).VirtualKey; }
            catch (FormatException) { } // DiscordMute says so; it presses nothing then
            (how, key, why) = OpenChatKey.Choose(_openKey.Value.Saved, settings.DiscordMode, discordKey);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            why = "the addon's saved data couldn't be read: " + ex.Message;
        }
        if (why != _openingLogged) Log.Info($"Opening chat with {how}: {why}");
        _openingLogged = why;
        return (how, key);
    }

    static void Press(OpenChatKey key)
    {
        var mods = new List<ushort>();
        if (key.Ctrl) mods.Add(NativeInput.VkControl);
        if (key.Alt) mods.Add(NativeInput.VkMenu);
        if (key.Shift) mods.Add(NativeInput.VkShift);
        NativeInput.Chord((ushort)key.VirtualKey, [.. mods]);
    }

    public async Task<DeliveryResult> DeliverAsync(string text)
    {
        await _restoring; // so the clipboard saved below is the user's, not the last dictation's line

        // Re-detect if the install moved or was patched away.
        if (Install is null || !File.Exists(Install.ExePath))
        {
            Forget();
            if (Install is null) return DeliveryResult.NotInstalled;
        }

        // Compare full paths: Retail and Classic also run a "Wow.exe".
        var front = NativeInput.ForegroundProcessPath();
        if (!string.Equals(front, Install.ExePath, StringComparison.OrdinalIgnoreCase))
        {
            Log.Info($"Not delivering: foreground is '{front ?? "unknown"}'");
            return DeliveryResult.NotInFront;
        }

        var (how, key) = Opening(Install);
        var wow = NativeInput.ForegroundWindow();
        var previous = Clipboard.ContainsText() ? Clipboard.GetText() : null;
        string? pasted = null; // the line on the clipboard, once it holds one of ours
        var blocker = new KeyBlocker(); // before the first key: keys pressed after it would be typed into chat
        var result = DeliveryResult.Sent;
        try
        {
            foreach (var line in ChatLines.Build(text))
            {
                if (pasted is not null) await HoldAsync(wow, LineHoldMs); // WoW must paste the last line first
                // The wait can be seconds: if another window took the focus meanwhile, the keys would go there.
                if (NativeInput.ForegroundWindow() != wow)
                {
                    // Only "/yap+" lines are in, which the addon holds without sending and drops after 5 s.
                    Log.Info("WoW lost the focus partway through; the rest of the message wasn't typed");
                    result = DeliveryResult.NotInFront;
                    break;
                }
                Clipboard.SetDataObject(line, copy: true, retryTimes: 10, retryDelay: 20);
                pasted = line;
                // Open the chat box. The key opens it only if it's closed (the addon empties an open one and
                // puts its text back after /yap); Enter toggles it.
                if (how == ChatOpening.Key) Press(key!);
                else NativeInput.Tap(NativeInput.VkReturn);
                await Task.Delay(KeyGapMs);
                NativeInput.Chord(NativeInput.VkV, NativeInput.VkControl); // paste
                await Task.Delay(KeyGapMs);
                NativeInput.Tap(NativeInput.VkReturn);            // submit (the addon's hardware event)
                await Task.Delay(KeyGapMs);
            }
        }
        finally
        {
            blocker.Dispose();
            if (blocker.Dropped > 0) Log.Info($"Held back {blocker.Dropped} key presses while typing into WoW");
            // In the background: the keys are in, so the user can play on while WoW gets round to pasting.
            if (pasted is not null) _restoring = RestoreAsync(wow, pasted, previous);
        }
        return result;
    }

    /// <summary>
    /// Waits at least <paramref name="minMs"/>, then until WoW's window has answered twice, 100 ms apart. WoW answers
    /// at the start of a frame, so after a stutter the first answer can come just before the frame that pastes; the
    /// second only comes once that frame is over.
    /// </summary>
    static async Task HoldAsync(IntPtr wow, int minMs)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        await Task.Delay(minMs);
        var answered = await Task.Run(() => NativeInput.Responds(wow, AnswerTimeoutMs)); // blocks: off the UI thread
        await Task.Delay(100);
        answered &= await Task.Run(() => NativeInput.Responds(wow, AnswerTimeoutMs));
        if (!answered) Log.Info($"WoW didn't answer within {AnswerTimeoutMs} ms; changing the clipboard anyway");
        else if (sw.ElapsedMilliseconds > minMs + 350) Log.Info($"WoW was busy: waited {sw.ElapsedMilliseconds} ms before changing the clipboard");
    }

    async Task RestoreAsync(IntPtr wow, string pasted, string? previous)
    {
        try
        {
            await HoldAsync(wow, RestoreAfterMs);
            // Something copied meanwhile stays: put back only what our line replaced.
            if (!Clipboard.ContainsText() || Clipboard.GetText() != pasted) return;
            // shortcut: restores text only; images/files on the clipboard are lost. Upgrade if users complain.
            if (previous != null) Clipboard.SetDataObject(previous, copy: true, retryTimes: 10, retryDelay: 20);
            else Clipboard.Clear();
        }
        catch (Exception ex)
        {
            Log.Error("Couldn't put the clipboard back", ex);
        }
    }
}
