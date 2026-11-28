using System.Text;
using System.Text.RegularExpressions;

namespace YapOMatic.Core;

/// <summary>Cleans Whisper output and drops known silence hallucinations.</summary>
public static partial class TranscriptFilter
{
    // Non-speech annotations Whisper emits: [BLANK_AUDIO], (music), [Music], *coughs* …
    [GeneratedRegex(@"\[[^\]]*\]|\([^)]*\)|\*[^*]*\*")]
    private static partial Regex Annotation();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    public static string Clean(IEnumerable<string> segments, IEnumerable<string> blocklist)
    {
        var text = string.Concat(segments);
        text = Annotation().Replace(text, " ");
        text = Whitespace().Replace(text, " ").Trim();

        var normalized = Normalize(text);
        if (normalized.Length == 0) return "";
        foreach (var phrase in blocklist)
            if (Normalize(phrase) == normalized)
                return "";
        return text;
    }

    /// <summary>Lowercase, letters/digits/spaces only — for comparing against the blocklist.</summary>
    public static string Normalize(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var c in s.ToLowerInvariant())
            sb.Append(char.IsLetterOrDigit(c) ? c : ' ');
        return Whitespace().Replace(sb.ToString(), " ").Trim();
    }
}
