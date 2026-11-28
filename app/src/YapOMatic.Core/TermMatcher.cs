namespace YapOMatic.Core;

/// <summary>
/// Finds game terms (items, spells, places) a speech engine misheard, by sound: "Camp Tarajo" for
/// "Camp Taurajo". It proposes and never rewrites on its own. In the app
/// and not the addon because it needs nothing live from the game, only a term list and a list of
/// ordinary words, and 30,000 terms are cheap here.
/// </summary>
public sealed class TermMatcher
{
    public sealed record Term(string Text, string Kind);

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
    public static double SoundDistance(string a, string b)
    {
        var d = new double[a.Length + 1, b.Length + 1];
        for (var i = 0; i <= a.Length; i++) d[i, 0] = i;
        for (var j = 0; j <= b.Length; j++) d[0, j] = j;
        for (var i = 1; i <= a.Length; i++)
            for (var j = 1; j <= b.Length; j++)
            {
                var (x, y) = (a[i - 1], b[j - 1]);
                var cost = x == y ? 0 : SoundGroups.Any(g => g.Contains(x) && g.Contains(y)) ? 0.25 : 1;
                d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + cost);
                if (i > 1 && j > 1 && x == b[j - 2] && a[i - 2] == y) d[i, j] = Math.Min(d[i, j], d[i - 2, j - 2] + 1);
            }
        return d[a.Length, b.Length];
    }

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
        if (_nearestCommon.TryGetValue(key, out var known)) return known;
        _commonByLength ??= _common.Select(Compared).Where(k => k.Length > 0).Distinct()
            .GroupBy(k => k.Length).ToDictionary(g => g.Key, g => g.ToList());
        var best = (double)key.Length;
        // A word that differs in length by more than the best so far can't be nearer.
        for (var spread = 0; spread <= best; spread++)
            foreach (var len in spread == 0 ? [key.Length] : new[] { key.Length - spread, key.Length + spread })
                if (_commonByLength.TryGetValue(len, out var list))
                    foreach (var k in list) best = Math.Min(best, SoundDistance(key, k));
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
                var d = SoundDistance(key, k);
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
