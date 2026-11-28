using System.Text.RegularExpressions;

namespace YapOMatic.Core;

/// <summary>How a transcript is measured against what was really said (the developer tool).</summary>
public static class Scoring
{
    /// <summary>
    /// Of the terms (names, places, slang) that were really said, how many the text has. A term was said
    /// when the right answer has it as a whole word, in any case; the text has it only in the term's own
    /// spelling, so "lfm" for "LFM" and "thral" for "Thrall" are both misses.
    /// </summary>
    public static (int Found, int Wanted, List<string> Missed) TermRecall(string truth, string text, IEnumerable<string> terms)
    {
        static bool Has(string s, string term, RegexOptions o) => Regex.IsMatch(s, $@"(?<![\w']){Regex.Escape(term)}(?![\w'])", o);
        var wanted = terms.Where(t => t.Length > 0).Distinct().Where(t => Has(truth, t, RegexOptions.IgnoreCase)).ToList();
        var missed = wanted.Where(t => !Has(text, t, RegexOptions.None)).ToList();
        return (wanted.Count - missed.Count, wanted.Count, missed);
    }
}
