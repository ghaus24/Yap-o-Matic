using System.Text.RegularExpressions;

namespace YapOMatic.Core;

/// <summary>
/// Finds game terms (items, spells, places) a speech engine misheard, by sound: "Camp Tarajo" for
/// "Camp Taurajo". <see cref="Match"/> proposes; <see cref="Correct"/>
/// writes in what <see cref="ForChat"/>'s setting proposes, which the app does before typing when
/// the player turned it on. In the app and not the addon because it needs nothing live from the game,
/// only a term list and a list of ordinary words, and 20,000 terms are cheap here.
/// </summary>
public sealed class TermMatcher
{
    public sealed record Term(string Text, string Kind);

    /// <summary>The game's names, "name&lt;TAB&gt;kind" a line (the developer tool writes it).</summary>
    public const string TermsFile = "terms-forever.tsv";
    /// <summary>Ordinary English words, one a line: never rewritten.</summary>
    public const string WordsFile = "english-words.txt";
    /// <summary>Where both ship with the app: Terms\ beside it.</summary>
    public static string ShippedFolder => Path.Combine(AppContext.BaseDirectory, "Terms");

    public static List<Term> ReadTerms(string path) =>
        [.. File.ReadLines(path).Where(l => !l.StartsWith('#')).Select(l => l.Split('\t')).Where(p => p.Length == 2).Select(p => new Term(p[0], p[1]))];

    public static HashSet<string> ReadWords(string path) =>
        File.ReadLines(path).Where(l => !l.StartsWith('#')).ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>A term made only of ordinary words (Rupture, Maul, Booty Bay): an engine spells it right.</summary>
    public static bool OrdinaryTerm(string text, IReadOnlySet<string> common) =>
        Regex.Split(text, "[^A-Za-z']+").Where(w => w.Length > 0)
            .All(w => common.Contains(w) || (w.EndsWith("'s", StringComparison.OrdinalIgnoreCase) && common.Contains(w[..^2])));

    /// <summary>
    /// The matcher as chat uses it, the setting the dry runs settled on:
    /// words compared by sound, and terms made only of ordinary words left out. Use with <see cref="Correct"/>.
    /// </summary>
    public static TermMatcher ForChat(IEnumerable<Term> terms, IReadOnlySet<string> common) =>
        new(terms.Where(t => !OrdinaryTerm(t.Text, common)), common, spoken: true);

    /// <summary><see cref="ForChat"/> from the lists in <paramref name="folder"/>.</summary>
    public static TermMatcher LoadForChat(string folder)
    {
        var common = ReadWords(Path.Combine(folder, WordsFile));
        var matcher = ForChat(ReadTerms(Path.Combine(folder, TermsFile)), common);
        matcher.NearestCommon("warm"); // builds the English words' index now, not in the first message
        return matcher;
    }

    /// <summary>Chat's narrowing: zones after a place word, weak ones too, 1.5 edits looser.</summary>
    public static readonly Places ChatPlaces = new(1.5, Weak: true);
    /// <summary>Chat's English check: a quarter edit nearer than the English reading, places trusted.</summary>
    public static readonly English ChatEnglish = new(0.25, TrustPlaces: true);

    /// <summary>The proposals chat writes in: <see cref="Match"/> with <see cref="ChatPlaces"/> and <see cref="ChatEnglish"/>.</summary>
    public List<Proposal> ChatProposals(string text, IEnumerable<string>? known, int skip) =>
        Match(text, known, skip, null, ChatPlaces, ChatEnglish);

    /// <summary>The text with <see cref="ChatProposals"/> written in.</summary>
    public string Correct(string text, IEnumerable<string>? known, int skip) => Apply(text, ChatProposals(text, known, skip));

    /// <summary>Words <paramref name="Start"/> .. +<paramref name="Words"/> of the text were heard as
    /// <paramref name="Heard"/> and are probably <paramref name="Written"/>. <paramref name="RunnerUp"/> is
    /// the distance of the next closest term (infinity when none was near).</summary>
    public sealed record Proposal(int Start, int Words, string Heard, string Written, string Kind, double Distance, double RunnerUp);

    /// <summary>
    /// The engine's confidence in each word of the text (<see cref="HeardWord.P"/>, one per space-separated
    /// word). A stretch whose least sure word is at or over <paramref name="Under"/> is left alone, and one
    /// under it may be <paramref name="Extra"/> edits further from its term than the usual limit.
    /// </summary>
    public sealed record Confidence(IReadOnlyList<float> P, float Under, double Extra = 0);

    /// <summary>
    /// Narrowing to places. A stretch right after a place word ("in", "at",
    /// "to", ...) is first compared with zones alone (kind "zone": zones, cities, dungeons), where it may
    /// be <paramref name="Extra"/> edits further than the usual limit, since far fewer terms compete. With
    /// <paramref name="Glued"/>, a word that starts with a place word run into it ("Endurotar") is also
    /// tried without it, against zones, and written back with the place word apart ("in Durotar").
    /// With <paramref name="Weak"/>, the words in <see cref="WeakPlaceWords"/> count as place words too.
    /// </summary>
    public sealed record Places(double Extra, bool Glued = true, bool Weak = false);

    /// <summary>
    /// The English reading as a rival. A stretch's English reading is each word that isn't ordinary
    /// replaced by the nearest ordinary word ("tank woot" as "tank wood"); its distance is the sum. A term
    /// is proposed only when it is at least <paramref name="Margin"/> edits nearer than that, and
    /// otherwise the stretch is left alone, keeping its words from other stretches, as if English won.
    /// With <paramref name="TrustPlaces"/>, a zone found after a place word (see <see cref="Places"/>) isn't
    /// checked: the place word already says it's a name.
    /// </summary>
    public sealed record English(double Margin, bool TrustPlaces = false);

    /// <summary>Words before a place: "I'm in Durotar", "going to Orgrimmar", "meet at the Crossroads".</summary>
    public static readonly IReadOnlySet<string> PlaceWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { "in", "at", "to", "from", "near", "into", "around", "inside", "outside", "through", "toward", "towards" };

    /// <summary>Words a place often follows when its place word was lost or never said: "in" heard as
    /// "and" or "on" ("and luck Modan"), and what players do in a zone ("doing Desolace").</summary>
    public static readonly IReadOnlySet<string> WeakPlaceWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { "and", "an", "on", "doing", "going", "go", "farming", "questing", "leveling", "levelling" };

    static bool IsPlaceWord(string word, Places places) =>
        PlaceWords.Contains(word) || (places.Weak && WeakPlaceWords.Contains(word));

    // Place words a speech engine runs into the next word: "Enduratar" for "in Durotar".
    static readonly string[] GluedPlaceWords = ["in", "en", "an", "inn"];

    // Letters a speech engine writes for one another: the addon's SOUND_GROUPS (Parse.lua), kept the same by a test.
    static readonly string[] SoundGroups = ["aeiouy", "bp", "cgkq", "dt", "lr", "mn", "gj", "fpv", "sxz", "csz"];

    readonly Dictionary<int, List<(string Key, Term Term)>> _byLength = [];
    readonly Dictionary<int, List<(string Key, Term Term)>> _zones = [];
    readonly HashSet<string> _common;
    readonly bool _spoken;
    Dictionary<int, List<string>>? _commonByLength;
    readonly Dictionary<string, double> _nearestCommon = [];

    /// <param name="terms">Game terms; of two with the same letters the first is kept.</param>
    /// <param name="common">Ordinary words, which are never rewritten.</param>
    /// <param name="spoken">Compare words as they sound, by <see cref="Spoken"/>, not as they are spelled.</param>
    public TermMatcher(IEnumerable<Term> terms, IEnumerable<string> common, bool spoken = false)
    {
        _common = new(common, StringComparer.OrdinalIgnoreCase);
        _spoken = spoken;
        var seen = new HashSet<string>();
        foreach (var t in terms)
        {
            var key = Compared(t.Text);
            if (key.Length == 0 || !seen.Add(key)) continue;
            if (!_byLength.TryGetValue(key.Length, out var list)) _byLength[key.Length] = list = [];
            list.Add((key, t));
            // A "zone" that is just an ordinary word ("City", "Nine": unused areas in the game's table) would
            // only stand in the way of real ones as a runner-up.
            if (t.Kind != "zone" || t.Text.Split(' ').All(_common.Contains)) continue;
            if (!_zones.TryGetValue(key.Length, out var zones)) _zones[key.Length] = zones = [];
            zones.Add((key, t));
        }
    }

    /// <summary>
    /// The addon's ns.SoundDistance: letter edits, a swap of neighbours as one, and a letter written for
    /// one that sounds alike as a quarter. For lowercase text.
    /// </summary>
    public static double SoundDistance(string a, string b) => SoundDistance(a, b, double.PositiveInfinity);

    /// <summary>
    /// <see cref="SoundDistance(string, string)"/>, giving up once it can only end over <paramref name="max"/>:
    /// then the result is over <paramref name="max"/> but may be less than the whole distance.
    /// </summary>
    public static double SoundDistance(string a, string b, double max)
    {
        // Three rows of the edit table (a swap looks two rows back), on the stack for words of usual length:
        // the app runs this tens of thousands of times a message.
        var w = b.Length + 1;
        Span<double> rows = w * 3 <= 512 ? stackalloc double[w * 3] : new double[w * 3];
        // Where the row two back, one back and this one start in rows; they rotate each row.
        int back2 = 0, back1 = w, row = 2 * w;
        for (var j = 0; j < w; j++) rows[back1 + j] = j;
        var lastMin = 0.0; // the smallest in the row one back
        for (var i = 1; i <= a.Length; i++)
        {
            rows[row] = i;
            var min = (double)i;
            var x = a[i - 1];
            for (var j = 1; j < w; j++)
            {
                var y = b[j - 1];
                var d = Math.Min(Math.Min(rows[back1 + j] + 1, rows[row + j - 1] + 1), rows[back1 + j - 1] + Cost(x, y));
                if (i > 1 && j > 1 && x == b[j - 2] && a[i - 2] == y) d = Math.Min(d, rows[back2 + j - 2] + 1);
                rows[row + j] = d;
                if (d < min) min = d;
            }
            // Every later cell comes from this row, or from the one before it plus a swap's 1.
            var floor = Math.Min(min, lastMin + 1);
            if (floor > max) return floor;
            lastMin = min;
            (back2, back1, row) = (back1, row, back2);
        }
        return rows[back1 + w - 1];
    }

    // A letter for another: 0 the same, a quarter when they sound alike (SoundGroups), else 1.
    static readonly double[,] LetterCost = BuildLetterCost();

    static double[,] BuildLetterCost()
    {
        var c = new double[26, 26];
        for (var x = 0; x < 26; x++)
            for (var y = 0; y < 26; y++)
            {
                var (cx, cy) = ((char)('a' + x), (char)('a' + y));
                c[x, y] = x == y ? 0 : SoundGroups.Any(g => g.Contains(cx) && g.Contains(cy)) ? 0.25 : 1;
            }
        return c;
    }

    static double Cost(char x, char y) =>
        x == y ? 0
        : x is >= 'a' and <= 'z' && y is >= 'a' and <= 'z' ? LetterCost[x - 'a', y - 'a']
        : SoundGroups.Any(g => g.Contains(x) && g.Contains(y)) ? 0.25 : 1;

    /// <summary>How far a heard stretch may be from a term, by its letters: the addon's channel-word limits.</summary>
    static int Limit(int letters) => letters <= 3 ? 0 : letters <= 6 ? 1 : 2;

    static string Key(string s) => new(s.ToLowerInvariant().Where(c => c is >= 'a' and <= 'z').ToArray());

    // What a stretch is compared by: its letters, or with spoken, what they sound like word by word.
    string Compared(string s) => _spoken ? string.Concat(s.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => Spoken(Key(w)))) : Key(s);

    /// <summary>
    /// A word's letters as they sound, so spellings of one sound compare as equal: "ph" as f, "au" and "aw"
    /// as o, "ck" as k, "wh" as w, "qu" as kw, a c before e, i or y as s, a j between vowels as h (Taurajo,
    /// said "Tau-ra-ho"), a consonant written twice once, a silent e at the end dropped. For lowercase letters.
    /// </summary>
    public static string Spoken(string word)
    {
        static bool Vowel(char c) => "aeiouy".Contains(c);
        var s = new System.Text.StringBuilder();
        for (var i = 0; i < word.Length; i++)
        {
            var c = word[i];
            var next = i + 1 < word.Length ? word[i + 1] : '\0';
            var two = $"{c}{next}";
            if (two is "ph") { s.Append('f'); i++; }
            else if (two is "au" or "aw") { s.Append('o'); i++; }
            else if (two is "ck") { s.Append('k'); i++; }
            else if (two is "wh") { s.Append('w'); i++; }
            else if (two is "qu") { s.Append("kw"); i++; }
            else if (c == 'c' && next is 'e' or 'i' or 'y') s.Append('s');
            else if (c == 'j' && i > 0 && Vowel(word[i - 1]) && Vowel(next)) s.Append('h');
            else if (c == 'e' && i == word.Length - 1 && i >= 3 && !Vowel(word[i - 1])) { }
            else s.Append(c);
        }
        // A consonant written twice is said once ("Hillsbrad"); "oo" and "ee" are sounds of their own.
        var r = new System.Text.StringBuilder();
        foreach (var c in s.ToString())
            if (r.Length == 0 || r[^1] != c || Vowel(c)) r.Append(c);
        return r.ToString();
    }

    // A word without the punctuation around it: "Tarajo." -> "Tarajo".
    static (string Pre, string Core, string Post) Parts(string word)
    {
        var (from, to) = (0, word.Length);
        while (from < to && !char.IsLetterOrDigit(word[from])) from++;
        while (to > from && !char.IsLetterOrDigit(word[to - 1])) to--;
        return (word[..from], word[from..to], word[to..]);
    }

    bool Ordinary(string core) =>
        !core.Any(char.IsLetter) || _common.Contains(core) || (core.EndsWith("'s", StringComparison.OrdinalIgnoreCase) && _common.Contains(core[..^2]));

    /// <summary>
    /// Proposals for the text, over stretches of one to three words. A stretch of only ordinary words, or
    /// of words in <paramref name="known"/> (names the engine was given), is left alone. A term is
    /// proposed when it is within the limit for its length and no other term is less than one edit behind
    /// it; a stretch that already is a term proposes nothing and keeps its words from other stretches.
    /// The first <paramref name="skip"/> words (the channel word and a whisper's name, which the addon
    /// reads) are never part of a stretch: "Wisper" is the whisper channel, not the item "Whisper".
    /// With <paramref name="confidence"/>, only stretches the engine was unsure of are looked at (see
    /// <see cref="Confidence"/>); it's ignored when it doesn't have one value per word. With
    /// <paramref name="places"/>, a stretch after a place word looks among zones first (see <see cref="Places"/>).
    /// </summary>
    public List<Proposal> Match(string text, IEnumerable<string>? known = null, int skip = 0, Confidence? confidence = null, Places? places = null, English? english = null)
    {
        var names = new HashSet<string>((known ?? []).SelectMany(k => k.Split(' ', StringSplitOptions.RemoveEmptyEntries)), StringComparer.OrdinalIgnoreCase);
        var cores = text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => Parts(w).Core).ToArray();
        if (confidence is not null && confidence.P.Count != cores.Length) confidence = null;
        var found = new List<Proposal>();
        for (var i = skip; i < cores.Length; i++)
            for (var n = 1; n <= Math.Min(3, cores.Length - i); n++)
            {
                var window = cores[i..(i + n)];
                if (window.All(w => Ordinary(w) || names.Contains(w))) continue;
                // The least sure word speaks for the stretch: in "and luck Modan" Whisper was sure of "luck".
                if (confidence is not null && Enumerable.Range(i, n).Min(k => confidence.P[k]) >= confidence.Under) continue;
                var heard = string.Join(' ', window);
                var extra = confidence?.Extra ?? 0;
                // After a place word a zone wins over anything else close: "in Mogor" is nearer the spell
                // Vigor than Mulgore, but nothing else among zones is as near.
                var zone = places is not null && i > skip && IsPlaceWord(cores[i - 1], places)
                    ? Closest(_zones, Compared(heard), extra + places.Extra) : default;
                var afterPlace = zone.Term is not null;
                var (term, distance, runnerUp) = afterPlace ? zone : Closest(_byLength, Compared(heard), extra);
                if (term is null) continue;
                // English as near as the term, or nearer: written as heard, which proposes nothing.
                if (english is not null && distance > 0 && !(afterPlace && english.TrustPlaces)
                    && EnglishDistance(window, names) is var e && e - distance < english.Margin)
                    found.Add(new(i, n, heard, heard, "english", e, distance));
                else found.Add(new(i, n, heard, term.Text, term.Kind, distance, runnerUp));
            }
        // "Endurotar": a place word run into a zone's name. Only a word that is no ordinary word and no name.
        if (places is { Glued: true })
            for (var i = skip; i < cores.Length; i++)
            {
                if (Ordinary(cores[i]) || names.Contains(cores[i])) continue;
                if (confidence is not null && confidence.P[i] >= confidence.Under) continue;
                var key = Key(cores[i]);
                foreach (var glued in GluedPlaceWords.Where(g => key.StartsWith(g) && key.Length - g.Length >= 4))
                    if (Closest(_zones, Compared(key[glued.Length..]), (confidence?.Extra ?? 0) + places.Extra) is { Term: { } z } m)
                        found.Add(new(i, 1, cores[i], "in " + z.Text, z.Kind, m.Distance, m.RunnerUp));
            }
        // The closest stretch wins the words it covers, the longer one on a tie: "in Durotar" is two edits
        // from Durotar and would swallow the "in", but "Durotar" alone is none.
        var taken = new bool[cores.Length];
        var proposals = new List<Proposal>();
        foreach (var p in found.OrderBy(p => p.Distance).ThenByDescending(p => p.Words))
        {
            var span = Enumerable.Range(p.Start, p.Words);
            if (span.Any(i => taken[i])) continue;
            foreach (var i in span) taken[i] = true;
            if (p.Written != p.Heard) proposals.Add(p);
        }
        return [.. proposals.OrderBy(p => p.Start)];
    }

    // How far the words are from ordinary English: 0 for an ordinary word or a name, else the distance to
    // the nearest ordinary word, as compared (by sound with spoken).
    double EnglishDistance(string[] words, HashSet<string> names) =>
        words.Where(w => !Ordinary(w) && !names.Contains(w)).Sum(w => NearestCommon(Compared(w)));

    double NearestCommon(string key)
    {
        lock (_nearestCommon) return NearestCommonLocked(key);
    }

    double NearestCommonLocked(string key)
    {
        if (_nearestCommon.TryGetValue(key, out var known)) return known;
        _commonByLength ??= _common.Select(Compared).Where(k => k.Length > 0).Distinct()
            .GroupBy(k => k.Length).ToDictionary(g => g.Key, g => g.ToList());
        var best = (double)key.Length;
        // A word that differs in length by more than the best so far can't be nearer.
        for (var spread = 0; spread <= best; spread++)
            foreach (var len in spread == 0 ? [key.Length] : new[] { key.Length - spread, key.Length + spread })
                if (_commonByLength.TryGetValue(len, out var list))
                    foreach (var k in list) best = Math.Min(best, SoundDistance(key, k, best));
        return _nearestCommon[key] = best;
    }

    (Term? Term, double Distance, double RunnerUp) Closest(Dictionary<int, List<(string Key, Term Term)>> terms, string key, double extra)
    {
        if (key.Length == 0) return default;
        var limit = Limit(key.Length) + extra;
        var reach = (int)Math.Ceiling(limit) + 1;
        Term? best = null;
        var (d1, d2) = (double.PositiveInfinity, double.PositiveInfinity);
        // A term whose length differs by more than limit + 1 can be neither the match nor a runner-up that matters.
        for (var len = Math.Max(1, key.Length - reach); len <= key.Length + reach; len++)
        {
            if (!terms.TryGetValue(len, out var list)) continue;
            foreach (var (k, t) in list)
            {
                // Past limit + 1 only "too far" matters: the match must be within the limit and a whole
                // edit ahead of the next. So a runner-up over that may be shown nearer than it is.
                var d = SoundDistance(key, k, Math.Min(d2, limit + 1));
                if (d < d1) (best, d2, d1) = (t, d1, d);
                else if (d < d2) d2 = d;
            }
        }
        return d1 <= limit && (d1 == 0 || d2 - d1 >= 1) ? (best, d1, d2) : default;
    }

    /// <summary>The text with the proposals written in, keeping the punctuation around each stretch.</summary>
    public static string Apply(string text, IEnumerable<Proposal> proposals)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        foreach (var p in proposals.OrderByDescending(p => p.Start))
        {
            var written = Parts(words[p.Start]).Pre + p.Written + Parts(words[p.Start + p.Words - 1]).Post;
            words.RemoveRange(p.Start, p.Words);
            words.Insert(p.Start, written);
        }
        return string.Join(' ', words);
    }
}
