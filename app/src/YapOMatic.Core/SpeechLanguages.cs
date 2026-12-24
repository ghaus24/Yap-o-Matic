namespace YapOMatic.Core;

/// <summary>
/// The speech languages offered on the Speech engine page (GLOSSARY.md, <i>Speech language</i>), saved as
/// <see cref="DictationSettings.Language"/>. Whisper is told it; Parakeet works the language out itself. The
/// interface stays English; each language shows its own name too, so a player finds theirs.
/// </summary>
public static class SpeechLanguages
{
    public static readonly (string Code, string Name)[] All =
    [
        ("en", "English"),
        ("de", "German (Deutsch)"),
        ("fr", "French (Français)"),
        ("es", "Spanish (Español)"),
        ("it", "Italian (Italiano)"),
        ("pt", "Portuguese (Português)"),
        ("ru", "Russian (Русский)"),
        ("pl", "Polish (Polski)"),
    ];

    /// <summary>The name to show for a code; a code that isn't offered (typed into the settings file) as it is.</summary>
    public static string Name(string code) =>
        All.FirstOrDefault(l => l.Code.Equals(code, StringComparison.OrdinalIgnoreCase)).Name ?? code;
}
