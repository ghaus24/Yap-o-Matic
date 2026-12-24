namespace YapOMatic.Core;

/// <summary>
/// The copy in WoW against the bundled one. Newer: a later version than this app carries (the CurseForge app
/// updated it ahead of the app), left alone: the app never downgrades (docs/adr/0002, rule 3).
/// </summary>
public enum AddonState { NotInstalled, UpToDate, Outdated, Newer, Linked }

/// <summary>
/// Copies the bundled addon into &lt;flavor&gt;\Interface\AddOns\YapOMatic. A folder that is a link
/// (a developer's junction to a checkout) is never touched: deleting through it would delete
/// the checkout.
/// </summary>
public static class AddonInstaller
{
    public const string Name = "YapOMatic";

    /// <summary>
    /// The oldest addon protocol this app works with: the installed .toc's "## X-YapOMatic-Protocol: N". Raise it
    /// only when the commands the app types or the saved file it reads change shape (docs/adr/0002, rule 2).
    /// </summary>
    public const int MinProtocol = 1;

    public static string Target(string flavorDirectory) => Path.Combine(flavorDirectory, "Interface", "AddOns", Name);

    /// <summary>"## Version: 0.1.0" from the .toc, or null.</summary>
    public static string? Version(string addonDirectory) => TocField(addonDirectory, "Version");

    /// <summary>"## X-YapOMatic-Protocol: 1" from the .toc; null if it has none (versions before 0.39) or no .toc.</summary>
    public static int? Protocol(string addonDirectory) =>
        int.TryParse(TocField(addonDirectory, "X-YapOMatic-Protocol"), out var n) ? n : null;

    /// <summary>The installed copy speaks an older protocol than <see cref="MinProtocol"/> (no line counts as 0).</summary>
    public static bool BelowProtocol(string flavorDirectory) => (Protocol(Target(flavorDirectory)) ?? 0) < MinProtocol;

    static string? TocField(string addonDirectory, string field)
    {
        var toc = Path.Combine(addonDirectory, Name + ".toc");
        if (!File.Exists(toc)) return null;
        var prefix = $"## {field}:";
        return File.ReadLines(toc).Select(l => l.Trim())
            .FirstOrDefault(l => l.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))?[prefix.Length..].Trim();
    }

    public static bool IsLink(string path) => new DirectoryInfo(path) is { Exists: true } d && d.LinkTarget != null;

    public static AddonState State(string bundled, string flavorDirectory)
    {
        var target = Target(flavorDirectory);
        if (IsLink(target)) return AddonState.Linked;
        if (!Directory.Exists(target) || Version(target) is not { } installed) return AddonState.NotInstalled;
        var ours = Version(bundled);
        if (installed == ours) return SameFiles(bundled, target) ? AddonState.UpToDate : AddonState.Outdated;
        // Compared as numbers (0.10.0 > 0.9.0). A version that isn't one (a dev copy) is replaced.
        return System.Version.TryParse(installed, out var a) && System.Version.TryParse(ours, out var b) && a > b
            ? AddonState.Newer : AddonState.Outdated;
    }

    /// <summary>Replaces the installed copy with the bundled one. Refuses a linked folder.</summary>
    public static void Install(string bundled, string flavorDirectory)
    {
        if (!File.Exists(Path.Combine(bundled, Name + ".toc"))) throw new DirectoryNotFoundException($"The bundled addon is missing ({bundled}).");
        var target = Target(flavorDirectory);
        if (IsLink(target)) throw new InvalidOperationException($"{target} is a link to another folder; leaving it alone.");
        if (Directory.Exists(target)) Directory.Delete(target, recursive: true);
        foreach (var file in Directory.EnumerateFiles(bundled, "*", SearchOption.AllDirectories))
        {
            var dest = Path.Combine(target, Path.GetRelativePath(bundled, file));
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.Copy(file, dest);
        }
        // An install from when this was WoW Dictate: keep its saved options, and don't leave two addons loaded.
        OldName.CopySavedVariables(flavorDirectory);
        OldName.RemoveAddon(flavorDirectory);
    }

    /// <summary>
    /// Removes the installed copy when the app is uninstalled, and nothing else:
    /// only &lt;flavor&gt;\Interface\AddOns\YapOMatic, only if its .toc says it's Yap-o-Matic and the
    /// folder isn't a link, and only the files the app ships (<paramref name="bundled"/>). Any other
    /// file in there stays, and so does the folder then. Saved options (WoW's WTF folder) stay too.
    /// True if the addon's files were removed.
    /// </summary>
    public static bool Uninstall(string bundled, string flavorDirectory)
    {
        var target = Target(flavorDirectory);
        if (!Directory.Exists(target) || IsLink(target) || !IsOurs(target)) return false;
        var ours = Directory.EnumerateFiles(bundled, "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(bundled, f)).ToList();
        if (!ours.Contains(Name + ".toc")) return false; // no list of our files to go by

        foreach (var rel in ours)
        {
            var file = Path.GetFullPath(Path.Combine(target, rel));
            if (!file.StartsWith(target + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) continue;
            if (File.Exists(file) && !InsideLink(target, file)) File.Delete(file);
        }
        // 0.36.1–0.36.4 wrote where the status label is into the folder itself.
        var placement = Path.Combine(target, "AppOverlay.lua");
        if (File.Exists(placement)) File.Delete(placement);
        // Folders left empty, deepest first; a folder with anything else in it stays.
        foreach (var dir in Directory.EnumerateDirectories(target, "*", SearchOption.AllDirectories).OrderByDescending(d => d.Length).Append(target))
            if (!IsLink(dir) && !InsideLink(target, Path.Combine(dir, "_")) && !Directory.EnumerateFileSystemEntries(dir).Any())
                Directory.Delete(dir);
        return true;
    }

    static bool IsOurs(string addonDirectory)
    {
        var toc = Path.Combine(addonDirectory, Name + ".toc");
        return File.Exists(toc) && File.ReadLines(toc).Any(l => l.Trim().Equals("## Title: Yap-o-Matic", StringComparison.OrdinalIgnoreCase));
    }

    // A subfolder of the addon that is a link: never delete through it.
    static bool InsideLink(string root, string file)
    {
        for (var dir = Path.GetDirectoryName(file); dir != null && dir.Length > root.Length; dir = Path.GetDirectoryName(dir))
            if (IsLink(dir)) return true;
        return false;
    }

    // Same version but edited files (a newer build of the app) still counts as outdated.
    static bool SameFiles(string a, string b)
    {
        var files = Directory.EnumerateFiles(a, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(a, f)).ToList();
        return files.All(f => File.Exists(Path.Combine(b, f))
                              && File.ReadAllBytes(Path.Combine(a, f)).AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(b, f))));
    }
}
