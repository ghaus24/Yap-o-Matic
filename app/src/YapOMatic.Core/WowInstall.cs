namespace YapOMatic.Core;

/// <summary>A located WoW: Forever install.</summary>
public sealed record WowInstall(string Root, string FlavorDirectory, string ExePath, string? Version)
{
    static readonly string[] HelperExes = ["BlizzardError.exe", "Blizzard Error.exe", "BlizzardBrowser.exe"];

    /// <summary>
    /// Finds the install among candidate folders (each may be the WoW root or a flavor folder
    /// like "_forever_"). Matches on the product code in .flavor.info, not folder names.
    /// </summary>
    public static WowInstall? Detect(IEnumerable<string?> candidates, string productCode)
    {
        foreach (var candidate in candidates)
        {
            if (string.IsNullOrWhiteSpace(candidate)) continue;
            var dir = new DirectoryInfo(Environment.ExpandEnvironmentVariables(candidate.Trim()));
            if (!dir.Exists) continue;

            // Accept the root or a flavor folder inside it.
            var root = File.Exists(Path.Combine(dir.FullName, ".flavor.info")) && dir.Parent != null ? dir.Parent : dir;
            var found = FromRoot(root.FullName, productCode);
            if (found != null) return found;
        }
        return null;
    }

    static WowInstall? FromRoot(string root, string productCode)
    {
        foreach (var flavor in Directory.EnumerateDirectories(root, "_*_"))
        {
            var info = Path.Combine(flavor, ".flavor.info");
            if (!File.Exists(info) || !string.Equals(ReadFlavor(File.ReadAllText(info)), productCode, StringComparison.OrdinalIgnoreCase))
                continue;

            var exe = Directory.EnumerateFiles(flavor, "*.exe")
                .FirstOrDefault(f => !HelperExes.Contains(Path.GetFileName(f), StringComparer.OrdinalIgnoreCase));
            if (exe is null) continue;

            var buildInfo = Path.Combine(root, ".build.info");
            var version = File.Exists(buildInfo) ? ReadBuildVersion(File.ReadAllText(buildInfo), productCode) : null;
            return new WowInstall(root, flavor, exe, version);
        }
        return null;
    }

    /// <summary>.flavor.info: header line "Product Flavor!STRING:0", then the product code.</summary>
    public static string? ReadFlavor(string text) =>
        text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Skip(1).FirstOrDefault();

    /// <summary>
    /// .build.info: pipe-delimited table whose header names carry types ("Version!STRING:0").
    /// Returns the Version of the row whose Product matches.
    /// </summary>
    public static string? ReadBuildVersion(string text, string productCode)
    {
        var lines = text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length < 2) return null;
        var header = lines[0].Split('|').Select(h => h.Split('!')[0].Trim()).ToList();
        int product = header.IndexOf("Product"), version = header.IndexOf("Version");
        if (product < 0 || version < 0) return null;
        foreach (var line in lines.Skip(1))
        {
            var cols = line.Split('|');
            if (cols.Length > Math.Max(product, version)
                && string.Equals(cols[product].Trim(), productCode, StringComparison.OrdinalIgnoreCase))
                return cols[version].Trim();
        }
        return null;
    }

    /// <summary>Folders worth trying when the registry has nothing: the usual install spots on each fixed drive.</summary>
    public static IEnumerable<string> CommonLocations()
    {
        var pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        if (pf86.Length > 0) yield return Path.Combine(pf86, "World of Warcraft");
        foreach (var drive in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady))
        {
            yield return Path.Combine(drive.RootDirectory.FullName, "World of Warcraft");
            yield return Path.Combine(drive.RootDirectory.FullName, "Games", "World of Warcraft");
            yield return Path.Combine(drive.RootDirectory.FullName, "BattleNetGames", "World of Warcraft");
        }
    }
}
