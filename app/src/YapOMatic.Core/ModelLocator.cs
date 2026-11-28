namespace YapOMatic.Core;

public static class ModelLocator
{
    /// <summary>
    /// Finds the folder containing <paramref name="requiredFile"/>: the configured folder if set,
    /// else the first-run download folder (%LOCALAPPDATA%\YapOMatic\models). Dev builds use it too.
    /// </summary>
    public static string? FindModelsDirectory(string? configured, string requiredFile)
    {
        var dir = string.IsNullOrWhiteSpace(configured) ? Downloads.ModelsFolder : Environment.ExpandEnvironmentVariables(configured);
        return File.Exists(Path.Combine(dir, requiredFile)) ? dir : null;
    }
}
