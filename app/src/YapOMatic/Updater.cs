using Velopack;
using Velopack.Sources;

namespace YapOMatic;

/// <summary>
/// Updates through Velopack from the public repo's GitHub Releases. Checks soon after starting and then every
/// few hours, and downloads in the background; <see cref="TrayApp"/> applies a downloaded update while the app is
/// asleep (WoW not running), never in game. One left unapplied is installed by Velopack at the next start.
/// Does nothing in a copy Velopack didn't install (a dev build).
/// </summary>
sealed class Updater
{
    const string Repo = "https://github.com/ghaus24/Yap-o-Matic";

    /// <summary>For testing: a folder of Velopack releases (vpk pack's output) to update from instead of GitHub.</summary>
    const string SourceVariable = "YAPOMATIC_UPDATE_SOURCE";

    /// <summary>Set by Velopack's hook when this start is the restart after an update: the new version.</summary>
    public static string? RestartedInto { get; set; }

    readonly UpdateManager? _manager;
    VelopackAsset? _ready;
    bool _checking;

    public Updater()
    {
        try
        {
            var folder = Environment.GetEnvironmentVariable(SourceVariable);
            IUpdateSource source = string.IsNullOrEmpty(folder) ? new GithubSource(Repo, null, false) : new SimpleFileSource(new DirectoryInfo(folder));
            var manager = new UpdateManager(source);
            if (manager.IsInstalled) _manager = manager;
        }
        catch (Exception ex) { Log.Error("Updates: couldn't set up", ex); }
    }

    /// <summary>A downloaded update is waiting to be applied.</summary>
    public bool Ready => _ready != null;

    /// <summary>Looks for a newer release and downloads it. Problems (offline, GitHub down) go to the log; the next check tries again.</summary>
    public async Task CheckAsync()
    {
        if (_manager is null || _checking || _ready != null) return;
        _checking = true;
        try
        {
            var pending = _manager.UpdatePendingRestart;
            if (pending != null) { _ready = pending; return; }
            if (await _manager.CheckForUpdatesAsync() is not { } update)
            {
                Log.Info($"Updates: {_manager.CurrentVersion} is up to date");
                return;
            }
            Log.Info($"Updates: downloading {update.TargetFullRelease.Version}");
            await _manager.DownloadUpdatesAsync(update);
            _ready = update.TargetFullRelease;
            Log.Info($"Updates: {_ready.Version} downloaded; installs while asleep or at the next start");
        }
        // Offline, GitHub down, or no published release yet (404): one line, not a stack trace every few hours.
        catch (HttpRequestException ex) { Log.Info($"Updates: couldn't reach the update feed ({ex.Message})"); }
        catch (Exception ex) { Log.Error("Updates: check or download failed", ex); }
        finally { _checking = false; }
    }

    /// <summary>Exits, installs the downloaded update and starts the new version.</summary>
    public void ApplyAndRestart()
    {
        if (_manager is null || _ready is null) return;
        Log.Info($"Updates: installing {_ready.Version} and restarting");
        _manager.ApplyUpdatesAndRestart(_ready);
    }
}
