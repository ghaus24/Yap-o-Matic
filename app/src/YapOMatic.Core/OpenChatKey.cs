using MoonSharp.Interpreter;

namespace YapOMatic.Core;

/// <summary>How the app opens WoW's chat box for each line it types.</summary>
public enum ChatOpening
{
    /// <summary>Enter, as before the open-chat key: it toggles, so an open box is sent or closed.</summary>
    Enter,
    /// <summary>The open-chat key: opens chat only if it's closed, and the addon empties an open box first.</summary>
    Key,
}

/// <summary>
/// The addon's open-chat key (OpenChat.lua), a key WoW binds to "open chat only if it's closed", as the
/// addon's saved data names it: YapOMaticDB.openKey (bound, in WoW's binding name "ALT-CTRL-SHIFT-F7")
/// (null when none is bound). WoW writes that file at /reload or logout.
/// </summary>
public sealed record OpenChatKey(bool Ctrl, bool Alt, bool Shift, uint VirtualKey, string Binding)
{
    /// <summary>"ALT-CTRL-SHIFT-F7" → the key; null for anything else (the app presses only F1–F24 chords).</summary>
    public static OpenChatKey? Parse(string? binding)
    {
        if (string.IsNullOrEmpty(binding)) return null;
        var parts = binding.Split('-');
        var key = parts[^1];
        if (key.Length < 2 || key[0] != 'F' || !int.TryParse(key[1..], out var f) || f is < 1 or > 24) return null;
        var mods = parts[..^1];
        if (mods.Any(m => m is not ("ALT" or "CTRL" or "SHIFT"))) return null;
        return new OpenChatKey(mods.Contains("CTRL"), mods.Contains("ALT"), mods.Contains("SHIFT"), (uint)(0x70 + f - 1), binding);
    }

    /// <summary>
    /// How to open chat: the key once the addon has saved one, else Enter (the addon isn't loaded yet, is
    /// older, saved a key WoW won't see, or the key is off). Never the key when it's the one the app presses for Discord: Discord
    /// hooks its key everywhere and might take Ctrl+Alt+Shift+F7 as its own F7.
    /// </summary>
    public static (ChatOpening How, OpenChatKey? Key, string Why) Choose(string? saved, string discordMode, uint? discordKey)
    {
        if (Parse(saved) is not { } key)
            return (ChatOpening.Enter, null, saved is null ? "the addon hasn't saved an open-chat key" : $"the addon's open-chat key '{saved}' isn't one the app presses");
        // WoW's key bindings never see an F13-F24 key the app presses; 0.31.3's
        // F22 stays on disk until the 0.31.5 addon has saved F7 at a /reload.
        if (key.VirtualKey >= 0x7C)
            return (ChatOpening.Enter, null, $"the open-chat key {key.Binding} is one WoW doesn't see; /reload saves the new one");
        if (discordMode != "Off" && discordKey == key.VirtualKey)
            return (ChatOpening.Enter, null, $"the open-chat key {key.Binding} uses the Discord key");
        return (ChatOpening.Key, key, $"open-chat key {key.Binding}");
    }

    /// <summary>The key saved in the account file WoW wrote last (all of them hold the same key).</summary>
    public static string? Read(string flavorDirectory)
    {
        foreach (var f in AddonNames.Files(flavorDirectory).OrderByDescending(f => f.LastWriteTimeUtc))
        {
            try { return ParseSaved(File.ReadAllText(f.FullName)); }
            catch (IOException) { } // WoW is writing it: try the next, and this one again next time
        }
        return null;
    }

    /// <summary>YapOMaticDB.openKey from an account's saved file, run as Lua like the debug log.</summary>
    public static string? ParseSaved(string lua)
    {
        var script = new Script(CoreModules.None);
        try { script.DoString(lua); }
        catch (InterpreterException) { return null; }
        var db = script.Globals.Get("YapOMaticDB").Table;
        return db?.Get("openKey").Type == DataType.String ? db.Get("openKey").String : null;
    }
}
