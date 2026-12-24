using MoonSharp.Interpreter;

namespace YapOMatic.Core;

/// <summary>
/// The addon's own text logic (Parse.lua, which calls nothing of WoW's), run outside the game: the dev
/// tools score and diff with the code that runs in game, not a copy of it. Uses the addon's default
/// settings, except where <see cref="UseSaved"/> brought the player's.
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
    Table? _saved;
    DynValue? _process;

    /// <summary>
    /// Takes the player's own settings from WoW's saved file for the addon (YapOMaticDB: their
    /// corrections, slang, channel words, nicknames and names, as of their last /reload or logout), for
    /// <see cref="InChat"/>. A setting the file doesn't have is the default, as in game. False when the
    /// file has no settings.
    /// </summary>
    public bool UseSaved(string savedLua)
    {
        // WoW's saved file is Lua that only assigns tables; run here it has no file or system access.
        try { _script.DoString(savedLua, null, "YapOMatic.lua"); }
        catch (InterpreterException) { return false; }
        if (_script.Globals.Get("YapOMaticDB").Table is not { } db) return false;
        foreach (var pair in Defaults.Pairs)
            if (db.Get(pair.Key).IsNil()) db.Set(pair.Key, pair.Value);
        _saved = db;
        return true;
    }

    /// <summary>The names the saved settings always know (the addon's Player names box).</summary>
    public IEnumerable<string> SavedNames() => _saved?.Get("names").Table?.Values.Where(v => v.Type == DataType.String).Select(v => v.String) ?? [];

    /// <summary>
    /// What a dictation would become in chat, by all of the addon's text logic: the channel word (said,
    /// or misheard and matched by sound), the spoken commands, a whisper's name picked among the known
    /// <paramref name="names"/>, the corrections and slang, names fixed in the message, and the case.
    /// With <paramref name="saved"/> and <see cref="UseSaved"/>, by the player's settings instead of
    /// the defaults. Kind is "message", or why nothing is sent ("error", "cancel", "empty").
    /// The game itself is not asked, so who is in the group or was heard in chat isn't known here.
    /// </summary>
    public (string Kind, string? Target, string Text) InChat(string text, IEnumerable<string> names, bool saved = false)
    {
        // The text half of Core.lua's process(), which can't run here (it sends): keep the two in step.
        _process ??= _script.DoString("""
            return function(ns, text, cfg, names)
              local r = ns.Parse(text, cfg)
              if r.kind ~= "message" then return r.kind, nil, r.message or "" end
              if cfg.fixNames then
                if r.whisperWords then
                  local name, rest, ties = ns.PickWhisper(r.whisperWords, names, cfg.nicknames)
                  if ties then return "error", nil, "the name could be several people" end
                  if rest == "" then return "error", nil, "nothing to send after the name" end
                  r.target, r.text = "WHISPER:" .. name, ns.Cleanup(rest, cfg)
                end
                r.text = (ns.FixNames(r.text, names))
              end
              local fallback = cfg.default ~= "last" and cfg.default ~= "none" and cfg.default or "LAST"
              return "message", r.target or fallback, ns.ApplyCase(r.text, cfg)
            end
            """);
        var list = new Table(_script);
        foreach (var n in names) list.Append(DynValue.NewString(n));
        var result = _script.Call(_process, _ns, text, saved && _saved is not null ? _saved : Defaults, list).Tuple;
        return (result[0].String, result[1].CastToString(), result[2].CastToString() ?? "");
    }

    /// <summary>
    /// Whom the addon would whisper for a dictation, among <paramref name="names"/> in its order (ns.Parse, then
    /// ns.PickWhisper, as Core.lua's process() does): null when it isn't a whisper; Ties when names were
    /// equally close and nothing would be sent. With <paramref name="saved"/>, the player's nicknames.
    /// </summary>
    public (string? Name, IReadOnlyList<string>? Ties)? PickWhisper(string text, IEnumerable<string> names, bool saved = false)
    {
        var cfg = saved && _saved is not null ? _saved : Defaults;
        var parsed = _script.Call(_ns.Get("Parse"), text, cfg).Table;
        if (parsed.Get("whisperWords").Table is not { } words) return null;
        var list = new Table(_script);
        foreach (var n in names) list.Append(DynValue.NewString(n));
        var picked = _script.Call(_ns.Get("PickWhisper"), words, list, cfg.Get("nicknames")).Tuple;
        if (picked.Length > 2 && picked[2].Table is { } ties)
            return (null, ties.Values.Select(v => v.CastToString() ?? "").ToList());
        return (picked.Length > 0 ? picked[0].CastToString() : null, null);
    }

    /// <summary>
    /// What the addon makes of a dictation at first (ns.Parse): "message", or why nothing is sent ("error",
    /// "cancel", "empty"). With <paramref name="saved"/>, by the player's channel words and default channel.
    /// </summary>
    public string Kind(string text, bool saved = false) =>
        _script.Call(_ns.Get("Parse"), text, saved && _saved is not null ? _saved : Defaults).Table.Get("kind").String;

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
