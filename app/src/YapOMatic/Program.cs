using Velopack;
using YapOMatic.Core;

namespace YapOMatic;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        // First: Velopack runs the app with its own arguments when installing, updating and uninstalling;
        // it runs the hook and exits. Uninstalling deletes the install folder; the hook removes the rest.
        VelopackApp.Build()
            .OnBeforeUninstallFastCallback(_ =>
            {
                RemoveAddon();
                if (StartWithWindows.Enabled) StartWithWindows.Enabled = false; // only an entry that starts this copy
                RemoveDownloads();
            })
            // An update downloaded earlier installs now, before anything loads, unless the player turned that off.
            .SetAutoApplyOnStartup(SettingsStore.TryLoad(SettingsStore.DefaultPath)?.AutoUpdate ?? true)
            .OnRestarted(v => Updater.RestartedInto = v.ToString())
            .Run();

        var problem = CarryOverOldName();
        OldInstaller.Migrate(installed: Downloads.InstallRoot(AppContext.BaseDirectory) != null);
        if (problem != null)
        {
            MessageBox.Show("Yap-o-Matic used to be called WoW Dictate, and couldn't carry over your settings and speech files " +
                            $"from it:\n{problem}\n\nIf WoW Dictate is still running, close it (right-click its tray dot), " +
                            "then start Yap-o-Matic again.", "Yap-o-Matic");
            return;
        }

        using var single = new Mutex(true, @"Local\YapOMatic.SingleInstance", out var first);
        if (!first)
        {
            MessageBox.Show("Yap-o-Matic is already running (see the system tray).", "Yap-o-Matic");
            return;
        }

        Application.ThreadException += (_, e) => Log.Error("Unhandled UI exception", e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Error("Unhandled exception", e.ExceptionObject as Exception);

        ApplicationConfiguration.Initialize();
        // Always dark: the windows are designed for one dark theme, whatever Windows is set to.
        // Must come before any control is made.
#pragma warning disable WFO5001 // WinForms' dark mode is still marked experimental
        Application.SetColorMode(SystemColorMode.Dark);
#pragma warning restore WFO5001
        // Installed up front: no Control exists yet, so WinForms hasn't, and awaits after Task.Run
        // would resume off the UI thread (the clipboard then throws: it needs STA).
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());

        // First run (no settings yet, or files had to be downloaded): open the setup guide.
        var firstRun = !File.Exists(SettingsStore.DefaultPath);
        if (!EnsureDownloads(ref firstRun)) return;
        // The CUDA DLLs from the first-run download are found through PATH when the speech
        // library loads its GPU backend.
        if (Directory.Exists(Downloads.CudaFolder))
            Environment.SetEnvironmentVariable("PATH", Downloads.CudaFolder + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH"));

        using var app = new TrayApp(firstRun);
        Application.Run(app);
    }

    /// <summary>
    /// Settings, downloads and the Start with Windows entry from when this was WoW Dictate, moved to the
    /// new name before anything reads them. Null if it went fine (or there was nothing), else what went wrong.
    /// </summary>
    static string? CarryOverOldName()
    {
        try
        {
            OldName.MoveFolder(SettingsStore.DefaultDirectory);
            OldName.MoveFolder(Downloads.LegacyRoot);
            StartWithWindows.CarryOverOldName();
            return null;
        }
        catch (Exception ex) { return ex.Message; }
    }

    /// <summary>
    /// Run when uninstalling: removes the addon from WoW, found the same way as when installing it
    /// (the configured folder, else automatically). No windows; problems go to the log.
    /// </summary>
    static void RemoveAddon()
    {
        try
        {
            var settings = File.Exists(SettingsStore.DefaultPath) ? SettingsStore.LoadOrCreate(SettingsStore.DefaultPath) : new DictationSettings();
            if (new WowDelivery(settings).Install is not { } wow) { Log.Info("Uninstall: WoW: Forever not found; no addon to remove"); return; }
            var removed = AddonInstaller.Uninstall(TrayApp.BundledAddon, wow.FlavorDirectory);
            Log.Info(removed ? $"Uninstall: removed {AddonInstaller.Target(wow.FlavorDirectory)}"
                             : $"Uninstall: no addon removed from {AddonInstaller.Target(wow.FlavorDirectory)} (not there, or a linked folder)");
        }
        catch (Exception ex) { Log.Error("Uninstall: couldn't remove the addon", ex); }
    }

    /// <summary>
    /// Run when uninstalling: deletes the speech models and CUDA files (about 2 GB). Settings, the log and
    /// debug recordings stay, as the player's own.
    /// </summary>
    static void RemoveDownloads()
    {
        foreach (var folder in new[] { Downloads.ModelsFolder, Downloads.CudaFolder })
            try
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
                Log.Info($"Uninstall: deleted {folder}");
            }
            catch (Exception ex) { Log.Error($"Uninstall: couldn't delete {folder}", ex); }
    }

    /// <summary>Runs the first-run download if model or CUDA files are missing. False = user quit.</summary>
    static bool EnsureDownloads(ref bool firstRun)
    {
        DictationSettings settings;
        try { settings = SettingsStore.LoadOrCreate(SettingsStore.DefaultPath); }
        catch { return true; } // TrayApp reports a broken settings file
        // Whisper and its CUDA files with an NVIDIA graphics card; Parakeet, for the processor, without one.
        var gpu = Downloads.HasNvidiaDriver();
        foreach (var gone in Downloads.RemoveRetired(Downloads.Root)) Log.Info($"Deleted {gone}: no longer used");
        var missing = Downloads.Missing(gpu, (item, file) => item.TargetFolder == "cuda"
            ? File.Exists(Path.Combine(Downloads.CudaFolder, file))
            : ModelLocator.FindModelsDirectory(settings.ModelsDirectory, Downloads.ModelFile(item, file)) != null);
        // An install from before 0.47.0 has the full-size Whisper model: the 8-bit one is offered in its place,
        // and declining it carries on with the old one. Not with a models folder of the player's own, which
        // downloads never go to.
        var replacing = missing.Contains(Downloads.LargeModel)
            && ModelLocator.FindModelsDirectory(settings.ModelsDirectory, Downloads.FullWhisperFile) != null;
        if (replacing && !string.IsNullOrWhiteSpace(settings.ModelsDirectory)) missing.Remove(Downloads.LargeModel);
        if (missing.Count == 0) return true;
        var canWait = replacing && missing.Count == 1;
        if (!replacing) firstRun = true;
        using var setup = new SetupForm(missing, gpu, replacing
            ? "This version of Yap-o-Matic uses a smaller copy of the Whisper speech model: just as accurate, half the size on disk, " +
              "and 0.7 GB less graphics memory while WoW runs. The old copy is deleted once this one is downloaded."
            : null, later: canWait);
        Application.Run(setup);
        if (setup.Completed)
            foreach (var gone in Downloads.RemoveRetired(Downloads.Root)) Log.Info($"Deleted {gone}: no longer used");
        return setup.Completed || canWait;
    }
}
