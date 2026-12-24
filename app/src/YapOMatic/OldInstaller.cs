using System.Diagnostics;
using Microsoft.Win32;
using Velopack.Locators;
using Velopack.Windows;
using YapOMatic.Core;

namespace YapOMatic;

/// <summary>
/// Up to 0.37 the app was installed by an Inno Setup installer into %LOCALAPPDATA%\Programs\Yap-o-Matic (or a
/// folder the player picked), with its downloads in %LOCALAPPDATA%\YapOMatic. The first start of the Velopack
/// install removes that copy silently, keeping settings; any start moves the downloads to %APPDATA%\YapOMatic.
/// </summary>
static class OldInstaller
{
    const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\{6F2B8C1E-4D7A-4E0B-9C61-3A5E2D9F7B14}_is1";

    /// <summary>For testing an install on a PC that has the old one: set to 1 to leave it alone.</summary>
    const string SkipVariable = "YAPOMATIC_KEEP_OLD_INSTALL";

    /// <summary>
    /// Run at every start, before the single-instance check; quick when there's nothing to do. The old copy is
    /// removed only by an installed app; the downloads move in any build, dev builds too.
    /// </summary>
    public static void Migrate(bool installed)
    {
        if (Environment.GetEnvironmentVariable(SkipVariable) == "1") return;
        if (installed)
            try { RemoveOldCopy(); }
            catch (Exception ex) { Log.Error("Couldn't remove the old Inno Setup install", ex); }
        try
        {
            foreach (var moved in Downloads.MoveLegacy(Downloads.LegacyRoot, Downloads.Root))
                Log.Info($"Moved {Path.Combine(Downloads.LegacyRoot, moved)} into {Downloads.Root}");
        }
        catch (Exception ex) { Log.Error($"Couldn't move the downloads from {Downloads.LegacyRoot}", ex); } // next start tries again
    }

    static void RemoveOldCopy()
    {
        if (FindUninstaller() is not { } uninstaller) return;
        var folder = Path.GetDirectoryName(uninstaller)!;
        Log.Info($"Removing the old install in {folder}");

        // Its uninstaller refuses while the old app runs, and the downloads can't move while it has them open.
        foreach (var p in Process.GetProcessesByName("YapOMatic"))
            using (p)
            {
                if (p.Id == Environment.ProcessId) continue;
                var path = NativeInput.ProcessPath((uint)p.Id);
                if (path is null || !string.Equals(Path.GetDirectoryName(path), folder, StringComparison.OrdinalIgnoreCase)) continue;
                p.Kill();
                p.WaitForExit(10_000);
            }

        // The uninstaller removes the old Start with Windows entry; it's put back here, for this copy.
        var startWithWindows = StartWithWindows.Present;
        // Silent: no questions, so the settings and downloads stay.
        using (var run = Process.Start(new ProcessStartInfo(uninstaller, "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART") { UseShellExecute = false }))
            run?.WaitForExit(120_000);
        // That process hands over to a copy of itself in %TEMP% and exits at once; the copy does the work and
        // deletes unins000.exe last. Until then it may still delete what's put back below.
        var deadline = DateTime.UtcNow.AddMinutes(2);
        while (File.Exists(uninstaller) && DateTime.UtcNow < deadline) Thread.Sleep(250);
        if (File.Exists(uninstaller)) { Log.Info("The old uninstaller didn't finish in 2 minutes"); return; }
        Log.Info("Old install removed");

        // What it removed that this copy needs: the Start menu shortcut (same name as this copy's), the
        // Start with Windows entry, and the addon (the old app's --remove-addon).
        try { new Shortcuts(VelopackLocator.Current).CreateShortcutForThisExe(ShortcutLocation.StartMenuRoot); }
        catch (Exception ex) { Log.Error("Couldn't put the Start menu shortcut back", ex); }
        if (startWithWindows) StartWithWindows.Enabled = true;
        ReinstallAddon();
    }

    static void ReinstallAddon()
    {
        try
        {
            var settings = File.Exists(SettingsStore.DefaultPath) ? SettingsStore.LoadOrCreate(SettingsStore.DefaultPath) : new DictationSettings();
            if (new WowDelivery(settings).Install is not { } wow) return;
            AddonInstaller.Install(TrayApp.BundledAddon, wow.FlavorDirectory);
            Log.Info($"Installed the addon again in {AddonInstaller.Target(wow.FlavorDirectory)}");
        }
        catch (Exception ex) { Log.Error("Couldn't install the addon again; it's installed when the app wakes", ex); }
    }

    /// <summary>
    /// The old copy's uninstaller: from its Apps-list entry, else in the default folder (the entry can be
    /// missing while the copy is there). Null when there's no old copy.
    /// </summary>
    static string? FindUninstaller()
    {
        using (var key = Registry.CurrentUser.OpenSubKey(UninstallKey))
            if (key?.GetValue("UninstallString") is string s && File.Exists(s.Trim('"'))) return s.Trim('"');
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Yap-o-Matic");
        var exe = Path.Combine(folder, "unins000.exe");
        return File.Exists(exe) && File.Exists(Path.Combine(folder, "YapOMatic.exe")) ? exe : null;
    }
}
