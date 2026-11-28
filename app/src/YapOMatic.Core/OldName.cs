using System.Text.RegularExpressions;

namespace YapOMatic.Core;

/// <summary>
/// Up to 0.14 this was called WoW Dictate. What an install of that left behind under the old name is
/// carried over once: the settings and download folders, the addon folder in WoW, and the addon's
/// saved options. Nothing here overwrites anything already there under the new name.
/// </summary>
public static partial class OldName
{
    public const string Name = "WowDictate";
    public const string Title = "WoW Dictate";

    /// <summary>The old folder next to <paramref name="current"/>: ...\YapOMatic gives ...\WowDictate.</summary>
    public static string Sibling(string current) => Path.Combine(Path.GetDirectoryName(current)!, Name);

    /// <summary>Renames the old folder to <paramref name="current"/> unless that already exists. True if it moved.</summary>
    public static bool MoveFolder(string current)
    {
        var old = Sibling(current);
        if (!Directory.Exists(old) || Directory.Exists(current)) return false;
        Directory.Move(old, current);
        return true;
    }

    /// <summary>
    /// Copies each WowDictate.lua under the flavor's WTF folder (per account and per character) to
    /// YapOMatic.lua beside it, with the variables renamed, wherever there is no YapOMatic.lua yet.
    /// The old files stay. Returns how many were copied.
    /// </summary>
    public static int CopySavedVariables(string flavorDirectory)
    {
        var wtf = Path.Combine(flavorDirectory, "WTF", "Account");
        if (!Directory.Exists(wtf)) return 0;
        var copied = 0;
        foreach (var old in Directory.EnumerateFiles(wtf, Name + ".lua", SearchOption.AllDirectories))
        {
            var current = Path.Combine(Path.GetDirectoryName(old)!, AddonInstaller.Name + ".lua");
            if (File.Exists(current)) continue;
            File.WriteAllText(current, Variable().Replace(File.ReadAllText(old), AddonInstaller.Name + "$1"));
            copied++;
        }
        return copied;
    }

    /// <summary>
    /// Removes the old addon folder from WoW so the addon isn't loaded twice. Only if its .toc says
    /// it's WoW Dictate and the folder isn't a link. True if it was removed.
    /// </summary>
    public static bool RemoveAddon(string flavorDirectory)
    {
        var old = Sibling(AddonInstaller.Target(flavorDirectory));
        var toc = Path.Combine(old, Name + ".toc");
        if (AddonInstaller.IsLink(old) || !File.Exists(toc)) return false;
        if (!File.ReadLines(toc).Any(l => l.Trim().Equals("## Title: " + Title, StringComparison.OrdinalIgnoreCase))) return false;
        Directory.Delete(old, recursive: true);
        return true;
    }

    // The top-level assignments WoW writes: "WowDictateDB = {", "WowDictateDebug = {", "WowDictateKnown = {".
    [GeneratedRegex(@"^WowDictate(DB|Debug|Known)\b", RegexOptions.Multiline)]
    private static partial Regex Variable();
}
