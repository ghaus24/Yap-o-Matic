namespace YapOMatic.Core;

/// <summary>
/// A global hotkey in Win32 RegisterHotKey terms, parsed from text like "Ctrl+Shift+F12".
/// </summary>
public sealed record HotkeyBinding(uint Modifiers, uint VirtualKey, string Display)
{
    public const uint ModAlt = 0x0001, ModControl = 0x0002, ModShift = 0x0004, ModWin = 0x0008;

    static readonly Dictionary<string, uint> ModifierNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ctrl"] = ModControl, ["control"] = ModControl,
        ["alt"] = ModAlt,
        ["shift"] = ModShift,
        ["win"] = ModWin, ["windows"] = ModWin,
    };

    static readonly Dictionary<string, uint> KeyNames = BuildKeyNames();

    static Dictionary<string, uint> BuildKeyNames()
    {
        var k = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase);
        for (var c = 'A'; c <= 'Z'; c++) k[c.ToString()] = c;
        for (var d = 0; d <= 9; d++) k[d.ToString()] = (uint)('0' + d);
        for (var f = 1; f <= 24; f++) k["F" + f] = (uint)(0x70 + f - 1);
        for (var n = 0; n <= 9; n++) k["NumPad" + n] = (uint)(0x60 + n);
        k["Space"] = 0x20; k["Enter"] = 0x0D; k["Tab"] = 0x09; k["Backspace"] = 0x08;
        k["Pause"] = 0x13; k["CapsLock"] = 0x14; k["ScrollLock"] = 0x91;
        k["PageUp"] = 0x21; k["PageDown"] = 0x22; k["End"] = 0x23; k["Home"] = 0x24;
        k["Left"] = 0x25; k["Up"] = 0x26; k["Right"] = 0x27; k["Down"] = 0x28;
        k["Insert"] = 0x2D; k["Delete"] = 0x2E;
        k["Multiply"] = 0x6A; k["Add"] = 0x6B; k["Subtract"] = 0x6D; k["Decimal"] = 0x6E; k["Divide"] = 0x6F;
        k["`"] = 0xC0; k["Tilde"] = 0xC0; k["-"] = 0xBD; k["="] = 0xBB;
        k["["] = 0xDB; k["]"] = 0xDD; k["\\"] = 0xDC; k[";"] = 0xBA; k["'"] = 0xDE;
        k[","] = 0xBC; k["."] = 0xBE; k["/"] = 0xBF;
        return k;
    }

    public static HotkeyBinding Parse(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            throw new FormatException("Hotkey is empty.");

        var parts = text.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        // "Ctrl++" style (plus key itself) isn't supported; use "Add" for numpad plus.
        uint mods = 0;
        for (var i = 0; i < parts.Length - 1; i++)
        {
            if (!ModifierNames.TryGetValue(parts[i], out var m))
                throw new FormatException($"Unknown modifier '{parts[i]}' in hotkey '{text}'. Use Ctrl, Alt, Shift or Win.");
            mods |= m;
        }

        var keyName = parts[^1];
        if (ModifierNames.ContainsKey(keyName))
            throw new FormatException($"Hotkey '{text}' has no main key, only modifiers.");
        if (!KeyNames.TryGetValue(keyName, out var vk))
            throw new FormatException($"Unknown key '{keyName}' in hotkey '{text}'.");

        return new HotkeyBinding(mods, vk, Normalize(mods, keyName));
    }

    static readonly Dictionary<uint, string> NamesByKey = KeyNames
        .GroupBy(kv => kv.Value).ToDictionary(g => g.Key, g => g.First().Key);

    /// <summary>Text for a pressed key ("Ctrl+Shift+F12"), or null for keys hotkeys can't use.</summary>
    public static string? Format(uint modifiers, uint virtualKey) =>
        NamesByKey.TryGetValue(virtualKey, out var name) ? Normalize(modifiers, name) : null;

    static string Normalize(uint mods, string key)
    {
        var names = new List<string>();
        if ((mods & ModControl) != 0) names.Add("Ctrl");
        if ((mods & ModAlt) != 0) names.Add("Alt");
        if ((mods & ModShift) != 0) names.Add("Shift");
        if ((mods & ModWin) != 0) names.Add("Win");
        names.Add(key.Length == 1 ? key.ToUpperInvariant() : char.ToUpperInvariant(key[0]) + key[1..]);
        return string.Join("+", names);
    }
}
