using MoonSharp.Interpreter;

namespace YapOMatic.Core;

/// <summary>
/// The addon's own text logic (Parse.lua, which calls nothing of WoW's), run outside the game: the dev
/// tools score and diff with the code that runs in game, not a copy of it. Uses the addon's default
/// settings.
/// </summary>
public sealed class AddonLua
{
    readonly Script _script = new(CoreModules.Preset_SoftSandbox);
    readonly Table _ns;

    public AddonLua(string parseLuaPath)
    {
        _ns = new Table(_script);
        // WoW calls each addon file as a chunk with (addonName, namespaceTable).
        _script.Call(_script.LoadString(File.ReadAllText(parseLuaPath), null, "Parse.lua"), "YapOMatic", _ns);
    }

    /// <summary>The addon in this repository: Parse.lua found from the running tool's folder upwards.</summary>
    public static AddonLua FromRepo()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            var path = Path.Combine(dir.FullName, "addon", "YapOMatic", "Parse.lua");
            if (File.Exists(path)) return new AddonLua(path);
        }
        throw new FileNotFoundException("addon\\YapOMatic\\Parse.lua wasn't found above " + AppContext.BaseDirectory);
    }

    Table Defaults => _ns.Get("Defaults").Table;

    /// <summary>What the addon's cleanup makes of a text: its corrections, slang spelling and final period.</summary>
    public string Cleanup(string text) => _script.Call(_ns.Get("Cleanup"), text, Defaults).String;

    /// <summary>
    /// Where the addon would send a dictation (ns.Parse): "message GUILD", "message WHISPER:Thrall send",
    /// "cancel", "error". Two texts with the same route go to the same place the same way.
    /// </summary>
    public string Route(string text)
    {
        var parsed = _script.Call(_ns.Get("Parse"), text, Defaults).Table;
        return string.Join(' ', new[] { parsed.Get("kind").String, parsed.Get("target").CastToString(), parsed.Get("force").CastToBool() ? "send" : null }
            .Where(s => !string.IsNullOrEmpty(s)));
    }

    /// <summary>
    /// What a right answer should have become (ns.Parse): the kind ("message", "error", "cancel",
    /// "empty"), where to ("GUILD", "WHISPER:Thrall", "REPLY"; null without a channel word) and the
    /// message. Given whom a whisper went to, the name is split off the way the addon does knowing that
    /// name (ns.PickWhisper), so "Whisper Thral, hi" is a whisper to Thrall when that's who got it.
    /// </summary>
    public (string Kind, string? Target, string Text) Expected(string text, string? whisperedTo = null)
    {
        var parsed = _script.Call(_ns.Get("Parse"), text, Defaults).Table;
        var (target, message) = (parsed.Get("target").CastToString(), parsed.Get("text").CastToString() ?? "");
        if (whisperedTo is not null && parsed.Get("whisperWords").Table is { } words)
        {
            var names = new Table(_script);
            names.Append(DynValue.NewString(whisperedTo));
            var picked = _script.Call(_ns.Get("PickWhisper"), words, names, Defaults.Get("nicknames"));
            var (name, rest) = picked.Type == DataType.Tuple ? (picked.Tuple[0], picked.Tuple.ElementAtOrDefault(1)) : (picked, null);
            if (name.Type == DataType.String && rest?.Type == DataType.String) (target, message) = ("WHISPER:" + name.String, Cleanup(rest.String));
        }
        return (parsed.Get("kind").String, string.IsNullOrEmpty(target) ? null : target, message);
    }

    /// <summary>
    /// How many leading words of a dictation aren't the message (ns.Parse): the channel word, misheard or
    /// not, and a whisper's name. 0 when the addon wouldn't send it. The term matcher starts after them.
    /// </summary>
    public int PrefixWords(string text)
    {
        var parsed = _script.Call(_ns.Get("Parse"), text, Defaults).Table;
        if (parsed.Get("kind").String != "message") return 0;
        return (int)(_script.Call(_ns.Get("Words"), text).Table.Length - parsed.Get("sendWords").Number - parsed.Get("restWords").Number);
    }

    /// <summary>
    /// What correcting <paramref name="heard"/> to <paramref name="meant"/> teaches (ns.DiffPairs): the
    /// "heard = written" pairs, and the words that only changed case.
    /// </summary>
    public (List<(string Heard, string Written)> Pairs, List<string> Slang) DiffPairs(string heard, string meant)
    {
        var result = _script.Call(_ns.Get("DiffPairs"), heard, meant).Tuple;
        var pairs = result[0].Table.Values.Select(p => (p.Table.Get(1).String, p.Table.Get(2).String)).ToList();
        return (pairs, result[1].Table.Values.Select(s => s.String).ToList());
    }

    /// <summary>The addon's distance by sound between two lowercase words (ns.SoundDistance).</summary>
    public double SoundDistance(string a, string b) => _script.Call(_ns.Get("SoundDistance"), a, b).Number;

    /// <summary>The game terms the default lists write a fixed way: the slang and what corrections turn into.</summary>
    public List<string> Terms() =>
        Defaults.Get("slang").Table.Values.Select(s => s.String)
            .Concat(Defaults.Get("corrections").Table.Values.Select(p => p.Table.Get(2).String))
            .Distinct().ToList();
}
