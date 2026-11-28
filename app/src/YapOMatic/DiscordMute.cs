using YapOMatic.Core;

namespace YapOMatic;

/// <summary>
/// Mutes Discord while dictating by pressing the key the user bound in Discord.
/// PushToMute holds it down while dictating. End() is idempotent
/// and is called on every way out of a dictation, so the key can't stay held.
/// </summary>
sealed class DiscordMute
{
    ushort _vk;
    string _mode = "Off";
    bool _active;

    public void Configure(DictationSettings s)
    {
        End();
        _mode = s.DiscordMode;
        _vk = (ushort)HotkeyBinding.Parse(s.DiscordKey).VirtualKey;
        if (_mode is not ("PushToMute" or "Off"))
            throw new FormatException($"DiscordMode must be PushToMute or Off, not '{_mode}'.");
        // If a previous run was killed while holding the key, Discord still thinks it's down.
        if (_mode == "PushToMute") NativeInput.KeyUp(_vk);
    }

    public void Begin()
    {
        if (_active || _mode == "Off") return;
        NativeInput.KeyDown(_vk);
        _active = true;
    }

    public void End()
    {
        if (!_active) return;
        _active = false;
        try
        {
            NativeInput.KeyUp(_vk);
        }
        catch (Exception ex)
        {
            Log.Error("Could not release Discord key", ex);
        }
    }

    /// <summary>Taps the key once so Discord's keybind recorder can capture it (F13+ isn't on keyboards).</summary>
    public void TapForBinding() => NativeInput.Tap(_vk);
}
