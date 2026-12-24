using System.Globalization;
using System.Text.RegularExpressions;

namespace YapOMatic.Core;

/// <summary>
/// WoW's own settings file, &lt;flavor&gt;\WTF\Config.wtf: plain text, one <c>SET name "value"</c> per line,
/// written by the game when you log out or exit. Only read, never written.
/// </summary>
public static partial class WowConfig
{
    public static string Path(string flavorDirectory) => System.IO.Path.Combine(flavorDirectory, "WTF", "Config.wtf");

    /// <summary>
    /// WoW's UI Scale: how big its interface is drawn. At 1 the screen is 768 of WoW's units tall; at 0.8 it's
    /// 960. Null when the file isn't there or doesn't say (then the game uses 1). <c>useUiScale "0"</c>, from
    /// older clients' "Use UI Scale" box left unticked, means 1 whatever uiScale says.
    /// </summary>
    public static double? UiScale(string flavorDirectory)
    {
        try
        {
            var path = Path(flavorDirectory);
            return File.Exists(path) ? ParseUiScale(File.ReadAllText(path)) : null;
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    public static double? ParseUiScale(string text)
    {
        string? Get(string name) =>
            Set().Matches(text).FirstOrDefault(m => m.Groups[1].Value.Equals(name, StringComparison.OrdinalIgnoreCase))?.Groups[2].Value;
        if (Get("useUiScale") == "0") return 1;
        return double.TryParse(Get("uiScale"), NumberStyles.Float, CultureInfo.InvariantCulture, out var s) && s is > 0.3 and < 3 ? s : null;
    }

    [GeneratedRegex(@"^\s*SET\s+(\S+)\s+""([^""]*)""", RegexOptions.Multiline | RegexOptions.IgnoreCase)]
    private static partial Regex Set();
}
