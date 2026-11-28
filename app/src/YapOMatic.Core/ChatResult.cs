namespace YapOMatic.Core;

public enum ChatVerdict { Unknown, Right, WrongText, WrongPlace, NotSent }

/// <summary>
/// What really became of a dictation in chat, against its right answer: the addon's debug log says
/// where it went and what was sent, and the right answer, read by the addon's own parser, says where
/// it should have gone and as what. Unlike the developer tool's what-ifs this is the outcome the player got,
/// with their settings, learned corrections and the names known at the time.
/// </summary>
public sealed record ChatResult(ChatVerdict Verdict, string Why)
{
    /// <summary>Null for a recording without a right answer.</summary>
    public static ChatResult? Of(DebugRecord r, AddonLua lua)
    {
        if (r.Label is not { Truth: { } truth } l) return null;
        if (!r.Ok) return new(ChatVerdict.NotSent, "the app: " + r.Result);
        // Emotes the app types itself ("Slash dance") and dictations made with the debug log off.
        if (l.Target is null && l.AddonResult is null) return new(ChatVerdict.Unknown, "not in the addon's debug log");

        var whisperedTo = l.Target?.StartsWith("WHISPER:") == true ? l.Target["WHISPER:".Length..] : null;
        // shortcut: the right answer is parsed with the addon's default channel words and corrections, so a
        // channel word or correction of the player's own can show as wrong; read their saved settings if it does.
        var want = lua.Expected(truth, whisperedTo);
        var meant = want.Kind == "message";
        if (l.Sent is null)
            return new(ChatVerdict.NotSent, (l.AddonResult ?? "nothing sent") + (meant ? "" : " (the right answer has nothing to send either)"));
        if (!meant) return new(ChatVerdict.WrongPlace, $"went to {l.Target}, but the right answer wouldn't be sent ({want.Kind})");

        var place = want.Target is null // no channel word was said: where it goes is the fallback's choice
            || string.Equals(want.Target, l.Target, StringComparison.OrdinalIgnoreCase)
            || (whisperedTo is not null && (want.Target == "REPLY"
                // The confirm box showed "To <name>" and Enter was pressed on it.
                || (want.Target.StartsWith("WHISPER:") && l.Source is "confirm" or "confirm-edited")));
        if (!place) return new(ChatVerdict.WrongPlace, $"went to {l.Target}, meant {want.Target}");
        return Words(want.Text).SequenceEqual(Words(l.Sent)) ? new(ChatVerdict.Right, "")
            : new(ChatVerdict.WrongText, $"sent \"{l.Sent}\", meant \"{want.Text}\"");
    }

    // Capitals and punctuation aren't a difference: the player's settings decide those.
    static IEnumerable<string> Words(string text) =>
        text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => new string([.. w.ToLowerInvariant().Where(char.IsLetterOrDigit)])).Where(w => w != "");
}
