namespace YapOMatic.Core;

/// <summary>Turns a transcript into the chat lines typed into WoW for the addon.</summary>
public static class ChatLines
{
    /// <summary>WoW's chat box holds 255 chars; leave room for the "/yap+ " prefix.</summary>
    public const int MaxChunk = 240;

    /// <summary>
    /// Splits at word boundaries into chunks of at most <paramref name="max"/> chars.
    /// All but the last are "/yap+ …" (append); the last is "/yap …" (process).
    /// </summary>
    public static List<string> Build(string text, int max = MaxChunk)
    {
        // Typed as-is: addons can't run emotes on this client, but a typed "/dance" works.
        if (SlashCommand(text) is { } command) return [command];

        var chunks = new List<string>();
        var current = "";
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            // A single word longer than a chunk (no spaces at all) gets hard-split.
            for (var w = word; w.Length > 0;)
            {
                var room = current.Length == 0 ? max : max - current.Length - 1;
                if (w.Length <= room)
                {
                    current = current.Length == 0 ? w : current + " " + w;
                    break;
                }
                if (current.Length > 0)
                {
                    chunks.Add(current);
                    current = "";
                    continue;
                }
                chunks.Add(w[..max]);
                w = w[max..];
            }
        }
        if (current.Length > 0) chunks.Add(current);

        return chunks.Select((c, i) => (i == chunks.Count - 1 ? "/yap " : "/yap+ ") + c).ToList();
    }

    /// <summary>
    /// "Slash dance." → "/dance", "slash roll 100" → "/roll 100", "/Dance." → "/dance"; otherwise null.
    /// </summary>
    public static string? SlashCommand(string text)
    {
        var words = text.Trim().TrimEnd('.', '!', '?', ',').Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        if (words.Count == 0) return null;
        if (words[0].StartsWith('/'))
            words[0] = words[0][1..];
        else if (words.Count >= 2 && Letters(words[0]) == "slash")
            words.RemoveAt(0);
        else
            return null;

        var command = Letters(words[0]);
        if (command.Length == 0) return null;
        words[0] = command;
        return "/" + string.Join(" ", words);
    }

    static string Letters(string word) => new(word.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
}
