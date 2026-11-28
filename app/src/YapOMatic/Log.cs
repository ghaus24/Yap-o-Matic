namespace YapOMatic;

/// <summary>
/// Minimal append-only log at %APPDATA%\YapOMatic\log.txt. Never logs audio. Past 1 MB (months of dictating)
/// it becomes log.old.txt, replacing the one before, so at most ~2 MB of old messages stay on disk.
/// </summary>
static class Log
{
    static readonly object Lock = new();
    public static string PathName { get; } = Path.Combine(Core.SettingsStore.DefaultDirectory, "log.txt");
    const long MaxBytes = 1 << 20;

    public static void Info(string message) => Write("INFO", message);
    public static void Error(string message, Exception? ex = null) =>
        Write("ERROR", ex is null ? message : $"{message}: {ex}");

    static void Write(string level, string message)
    {
        try
        {
            lock (Lock)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(PathName)!);
                if (new FileInfo(PathName) is { Exists: true, Length: > MaxBytes })
                    File.Move(PathName, Path.ChangeExtension(PathName, ".old.txt"), overwrite: true);
                File.AppendAllText(PathName, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {level} {message}{Environment.NewLine}");
            }
        }
        catch
        {
            // Logging must never take the app down.
        }
    }
}
