using MoonSharp.Interpreter;

namespace YapOMatic.Core;

/// <summary>
/// Reads the addon's "Player names", "Nicknames" and "Extra words" lists from WoW's saved file
/// (&lt;flavor&gt;\WTF\Account\&lt;ACCOUNT&gt;\SavedVariables\YapOMatic.lua), and the names each character
/// knew at its last logout (&lt;ACCOUNT&gt;\&lt;realm&gt;\&lt;character&gt;\SavedVariables\YapOMatic.lua).
/// WoW rewrites those files only at /reload or logout.
/// </summary>
public static class AddonNames
{
    /// <summary>
    /// A character's friends (with Battle.net friends) and guild roster at its last logout: the lists
    /// that outlast a session. Group and chat names would be stale, so the addon doesn't save them.
    /// </summary>
    public sealed record Known(IReadOnlyList<string> Friends, IReadOnlyList<string> Guild);

    /// <summary>One dictation in the addon's debug log (/yom debug log): what it became in game.</summary>
    /// <param name="At">Unix seconds.</param>
    /// <param name="Heard">The text the addon received (what the app typed).</param>
    /// <param name="Prefix">Heard words before the message (channel word, whisper name).</param>
    /// <param name="Suffix">Heard words after it ("send it").</param>
    /// <param name="Shown">The message after the addon's fixes, as sent or shown in the confirm box.</param>
    /// <param name="Sent">What was sent, after any edit in the confirm box.</param>
    /// <param name="Fix">What the player says they actually said (/yom fix).</param>
    /// <param name="Channel">"said", "misheard: Gild -> guild" or "fallback: last".</param>
    /// <param name="WhisperWord">The first word after "whisper", as heard.</param>
    /// <param name="Candidates">Known names closest to <paramref name="WhisperWord"/>, however far, closest first.</param>
    /// <param name="Ties">Names a whisper couldn't choose between ("A / B"); it wasn't sent.</param>
    /// <param name="Fixes">Names corrected inside the message ("Jayna -> Jaina Proud").</param>
    /// <param name="Known">How many names each source gave ("friend 12, guild 230").</param>
    /// <param name="TargetName">The player's target when it was a player ("First Surname").</param>
    /// <param name="Meant">Whom a whisper was meant for: the target, during a whisper test (/yom debug test).</param>
    /// <param name="Names">During a whisper test, every name the whisper was matched against, in the addon's order.</param>
    public sealed record DebugLogEntry(long At, string Heard, string? Mode, string? Target, string? Prefix, string? Suffix,
        string? Shown, string? Sent, string? Result, string? Name, string? Fix,
        string? Channel = null, string? WhisperWord = null, IReadOnlyList<Candidate>? Candidates = null,
        string? Ties = null, string? Fixes = null, string? Known = null,
        string? TargetName = null, string? Meant = null, IReadOnlyList<KnownName>? Names = null);

    /// <summary>A name the addon knew, and where from (group, target, guild, channel ...).</summary>
    public sealed record KnownName(string Name, string? From);

    /// <summary>A known name and its edit distance from the heard whisper word; From is its source (friend, guild, ...).</summary>
    public sealed record Candidate(string Name, int D, string? From);

    /// <summary>The debug logs of every account, oldest first.</summary>
    public static List<DebugLogEntry> ReadDebugLog(string flavorDirectory)
    {
        var all = new List<DebugLogEntry>();
        foreach (var f in Files(flavorDirectory))
        {
            try { all.AddRange(ParseDebugLog(File.ReadAllText(f.FullName))); }
            catch (IOException) { }
        }
        return all.OrderBy(e => e.At).ToList();
    }

    /// <summary>
    /// YapOMaticDebug.log from an account's saved file. The file is Lua, so it's run with no libraries
    /// (nothing but tables can come out) instead of pattern-matched.
    /// </summary>
    public static List<DebugLogEntry> ParseDebugLog(string lua)
    {
        if (!lua.Contains("YapOMaticDebug = ", StringComparison.Ordinal)) return [];
        if (Run(lua)?.Get("YapOMaticDebug").Table?.Get("log").Table is not { } log) return [];
        var list = new List<DebugLogEntry>();
        foreach (var v in log.Values)
        {
            if (v.Table is not { } t || t.Get("heard").CastToString() is not { } heard) continue;
            string? S(string k) => t.Get(k).Type == DataType.String ? t.Get(k).String : null;
            var candidates = t.Get("candidates").Table?.Values
                .Where(c => c.Table?.Get("name").Type == DataType.String)
                .Select(c => new Candidate(c.Table.Get("name").String, (int)(c.Table.Get("d").CastToNumber() ?? 0),
                    c.Table.Get("from").Type == DataType.String ? c.Table.Get("from").String : null))
                .ToList();
            // names and namesFrom are two lists side by side (Lua tables of strings keep their order).
            List<KnownName>? known = null;
            if (t.Get("names").Table is { } ns)
            {
                var from = t.Get("namesFrom").Table;
                known = [];
                for (var i = 1; i <= ns.Length; i++)
                    if (ns.Get(i).Type == DataType.String)
                        known.Add(new KnownName(ns.Get(i).String, from?.Get(i).Type == DataType.String ? from.Get(i).String : null));
            }
            list.Add(new DebugLogEntry((long)(t.Get("at").CastToNumber() ?? 0), heard, S("mode"), S("target"), S("prefix"),
                S("suffix"), S("shown"), S("sent"), S("result"), S("name"), S("fix"),
                S("channel"), S("whisperWord"), candidates, S("ties"), S("fixes"), S("known"),
                S("targetName"), S("meant"), known));
        }
        return list;
    }

    /// <summary>What the addon corrects on its own: YapOMaticDB's corrections (heard, written) and its slang words.</summary>
    public sealed record Corrections(IReadOnlyList<(string Heard, string Written)> Pairs, IReadOnlyList<string> Slang);

    /// <summary>The corrections of every account, as of the last /reload or logout.</summary>
    public static Corrections ReadCorrections(string flavorDirectory)
    {
        var (pairs, slang) = (new List<(string, string)>(), new List<string>());
        foreach (var f in Files(flavorDirectory))
        {
            try
            {
                var c = ParseCorrections(File.ReadAllText(f.FullName));
                pairs.AddRange(c.Pairs);
                slang.AddRange(c.Slang);
            }
            catch (IOException) { }
        }
        return new(pairs, slang);
    }

    /// <summary>YapOMaticDB's corrections and slang from an account's saved file, run as Lua like the debug log.</summary>
    public static Corrections ParseCorrections(string lua)
    {
        var db = Run(lua)?.Get("YapOMaticDB").Table;
        var pairs = db?.Get("corrections").Table?.Values
            .Where(v => v.Table is { } t && t.Get(1).Type == DataType.String && t.Get(2).Type == DataType.String)
            .Select(v => (v.Table.Get(1).String, v.Table.Get(2).String)).ToList() ?? [];
        var slang = db?.Get("slang").Table?.Values.Where(v => v.Type == DataType.String).Select(v => v.String).ToList() ?? [];
        return new(pairs, slang);
    }

    /// <summary>
    /// What the app needs of the addon's settings: whether it asks before sending, where its box opens, and how
    /// many of WoW's UI units tall the screen is (the label's scale: window height / this = pixels per unit).
    /// </summary>
    public sealed record BoxSettings(bool Confirm, BoxPlace? Place, double? UiHeight = null);

    /// <summary>
    /// Where the confirm box opens (placed in game with /yom move): a point of WoW's screen (TOPLEFT ...) and the
    /// offsets from it, as fractions of the screen's size; y counts up, as in WoW.
    /// </summary>
    public sealed record BoxPlace(string Point, double X, double Y);

    static readonly HashSet<string> Points = ["TOP", "TOPLEFT", "TOPRIGHT", "BOTTOM", "BOTTOMLEFT", "BOTTOMRIGHT", "LEFT", "RIGHT", "CENTER"];

    /// <summary>
    /// The addon's confirm mode and box place, as of the last /reload or logout: from the most recently saved
    /// account's file.
    /// </summary>
    public static BoxSettings ReadBox(string flavorDirectory)
    {
        var f = Files(flavorDirectory).OrderByDescending(x => x.LastWriteTimeUtc).FirstOrDefault();
        if (f is null) return new(false, null);
        try { return ParseBox(File.ReadAllText(f.FullName)); }
        catch (IOException) { return new(false, null); }
    }

    public static BoxSettings ParseBox(string lua)
    {
        var db = Run(lua)?.Get("YapOMaticDB").Table;
        var confirm = db?.Get("mode") is { Type: DataType.String } m && m.String == "confirm";
        BoxPlace? place = null;
        if (db?.Get("place").Table is { } p && p.Get("point") is { Type: DataType.String } point && Points.Contains(point.String)
            && p.Get("x").CastToNumber() is { } x && p.Get("y").CastToNumber() is { } y && Math.Abs(x) <= 1 && Math.Abs(y) <= 1)
            place = new(point.String, x, y);
        double? uiHeight = db?.Get("uiHeight").CastToNumber() is { } h && h is > 100 and < 10000 ? h : null;
        return new(confirm, place, uiHeight);
    }

    /// <summary>Saved files of every account on this install.</summary>
    public static IEnumerable<FileInfo> Files(string flavorDirectory)
    {
        var accounts = new DirectoryInfo(Path.Combine(flavorDirectory, "WTF", "Account"));
        if (!accounts.Exists) yield break;
        foreach (var account in accounts.EnumerateDirectories())
        {
            var f = new FileInfo(Path.Combine(account.FullName, "SavedVariables", "YapOMatic.lua"));
            if (f.Exists) yield return f;
        }
    }

    /// <summary>Per-character saved files (the known names), most recently written first.</summary>
    public static IEnumerable<FileInfo> CharacterFiles(string flavorDirectory)
    {
        var accounts = new DirectoryInfo(Path.Combine(flavorDirectory, "WTF", "Account"));
        if (!accounts.Exists) return [];
        return accounts.EnumerateDirectories()
            .SelectMany(a => a.EnumerateDirectories()) // realms (and the account's own SavedVariables)
            .SelectMany(r => r.EnumerateDirectories())  // characters
            .Select(c => new FileInfo(Path.Combine(c.FullName, "SavedVariables", "YapOMatic.lua")))
            .Where(f => f.Exists)
            .OrderByDescending(f => f.LastWriteTimeUtc)
            .ToList();
    }

    /// <summary>Changes whenever any of the files is rewritten; compare to skip re-reading.</summary>
    public static string Signature(string flavorDirectory) =>
        string.Join("|", Files(flavorDirectory).Concat(CharacterFiles(flavorDirectory)).Select(f => f.FullName + "@" + f.LastWriteTimeUtc.Ticks));

    /// <summary>
    /// Known names of every character, the one that logged out last first, deduplicated (a name is
    /// kept in friends if it's in both lists).
    /// </summary>
    public static Known ReadKnown(string flavorDirectory)
    {
        var parsed = new List<Known>();
        foreach (var f in CharacterFiles(flavorDirectory))
        {
            try { parsed.Add(ParseKnown(File.ReadAllText(f.FullName))); }
            catch (IOException) { } // WoW is writing it; the next dictation tries again
        }
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        List<string> Merge(Func<Known, IReadOnlyList<string>> list) => parsed.SelectMany(list).Where(seen.Add).ToList();
        var friends = Merge(k => k.Friends);
        return new Known(friends, Merge(k => k.Guild));
    }

    /// <summary>Names, spoken nicknames and extra words from all accounts, deduplicated, in file order.</summary>
    public static IReadOnlyList<string> Read(string flavorDirectory)
    {
        var all = new List<string>();
        foreach (var f in Files(flavorDirectory))
        {
            try { all.AddRange(Parse(File.ReadAllText(f.FullName))); }
            catch (IOException) { } // WoW is writing it; the next dictation tries again
        }
        return all.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>The strings in YapOMaticDB's names and words lists and both sides of its nicknames, in file order.</summary>
    public static IEnumerable<string> Parse(string lua) =>
        Run(lua)?.Get("YapOMaticDB").Table is { } db ? [.. Strings(db, "names"), .. Strings(db, "nicknames"), .. Strings(db, "words")] : [];

    /// <summary>YapOMaticKnown's friends and guild lists from one character's file.</summary>
    public static Known ParseKnown(string lua) =>
        Run(lua)?.Get("YapOMaticKnown").Table is { } k ? new([.. Strings(k, "friends")], [.. Strings(k, "guild")]) : new([], []);

    /// <summary>
    /// A saved file's globals. The file is Lua, so it's run with no libraries (nothing but tables can come
    /// out) instead of pattern-matched; null when it isn't valid Lua.
    /// </summary>
    static Table? Run(string lua)
    {
        var script = new Script(CoreModules.None);
        try { script.DoString(lua); }
        catch (InterpreterException) { return null; }
        return script.Globals;
    }

    /// <summary>The non-blank strings among a list's keys and values: a list's items, or a map's names and what they stand for.</summary>
    static IEnumerable<string> Strings(Table owner, string key)
    {
        if (owner.Get(key).Table is not { } t) yield break;
        foreach (var pair in t.Pairs)
            foreach (var v in new[] { pair.Key, pair.Value })
                if (v.Type == DataType.String && v.String.Trim() is { Length: > 0 } s) yield return s;
    }
}
