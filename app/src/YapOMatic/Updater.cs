using Velopack;
using Velopack.Sources;
using YapOMatic.Core;

namespace YapOMatic;

/// <summary>
/// Updates through Velopack from the public repo's GitHub Releases. <see cref="TrayApp"/> has it check soon after
/// starting and then every few hours; it downloads in the background, and TrayApp applies a downloaded update while
/// the app is asleep (WoW not running), never in game. One left unapplied is installed by Velopack at the next start.
/// With <see cref="DictationSettings.AutoUpdate"/> off, none of that happens by itself: the Settings window's
/// buttons check, download and install. Does nothing in a copy Velopack didn't install (a dev build).
/// </summary>
sealed class Updater
{
    const string Repo = "https://github.com/ghaus24/Yap-o-Matic";

    /// <summary>For testing: a folder of Velopack releases (vpk pack's output) to update from instead of GitHub.</summary>
    const string SourceVariable = "YAPOMATIC_UPDATE_SOURCE";

    /// <summary>Set by Velopack's hook when this start is the restart after an update: the new version.</summary>
    public static string? RestartedInto { get; set; }

    readonly UpdateManager? _manager;
    readonly SynchronizationContext? _ui = SynchronizationContext.Current;
    VelopackAsset? _ready;

    public UpdateStatus Status { get; private set; }

    /// <summary><see cref="Status"/> changed. Raised on the thread that made this.</summary>
    public event Action? Changed;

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
        Status = new(_manager is null ? UpdateStage.NotInstalled : UpdateStage.NotChecked);
    }

    /// <summary>A downloaded update is waiting to be applied.</summary>
    public bool Ready => _ready != null;

    /// <summary>
    /// Finds an update downloaded before this start and not installed, without going online. With automatic updates
    /// on, Velopack installed it before the app got this far.
    /// </summary>
    public void FindDownloaded()
    {
        try
        {
            if (_manager?.UpdatePendingRestart is not { } pending) return;
            _ready = pending;
            Set(new(UpdateStage.Ready, pending.Version.ToString()));
        }
        catch (Exception ex) { Log.Error("Updates: couldn't look for a downloaded update", ex); }
    }

    /// <summary>Looks for a newer release and downloads it. Problems (offline, GitHub down) go to the log; the next check tries again.</summary>
    public async Task CheckAsync()
    {
        if (_manager is null || Status.Busy || _ready != null) return;
        Set(new(UpdateStage.Checking));
        try
        {
            FindDownloaded();
            if (_ready != null) return;
            if (await _manager.CheckForUpdatesAsync() is not { } update)
            {
                Log.Info($"Updates: {_manager.CurrentVersion} is up to date");
                Set(new(UpdateStage.UpToDate, At: DateTime.Now));
                return;
            }
            var version = update.TargetFullRelease.Version.ToString();
            Log.Info($"Updates: downloading {version}");
            Set(new(UpdateStage.Downloading, version));
            await _manager.DownloadUpdatesAsync(update, percent => OnUi(() =>
            {
                // One posted late, after the download ended, mustn't undo what came after.
                if (Status.Stage == UpdateStage.Downloading) Set(Status with { Percent = percent });
            }));
            _ready = update.TargetFullRelease;
            Log.Info($"Updates: {version} downloaded");
            Set(new(UpdateStage.Ready, version));
        }
        // Offline, GitHub down, or no published release yet (404): one line, not a stack trace every few hours.
        catch (HttpRequestException ex)
        {
            Log.Info($"Updates: couldn't reach the update feed ({ex.Message})");
            Set(new(UpdateStage.Offline, At: DateTime.Now));
        }
        catch (Exception ex)
        {
            Log.Error("Updates: check or download failed", ex);
            Set(new(UpdateStage.Failed, At: DateTime.Now));
        }
    }

    /// <summary>Exits, installs the downloaded update and starts the new version.</summary>
    public void ApplyAndRestart()
    {
        if (_manager is null || _ready is null) return;
        Log.Info($"Updates: installing {_ready.Version} and restarting");
        _manager.ApplyUpdatesAndRestart(_ready);
    }

    /// <summary>Installs the downloaded update and starts the new version once the app has exited, which the caller sees to.</summary>
    public void ApplyAfterExit()
    {
        if (_manager is null || _ready is null) return;
        Log.Info($"Updates: installing {_ready.Version} and restarting, as asked in Settings");
        _manager.WaitExitThenApplyUpdates(_ready, silent: false, restart: true);
    }

    void Set(UpdateStatus status)
    {
        if (status == Status) return;
        Status = status;
        Changed?.Invoke();
    }

    void OnUi(Action action)
    {
        if (_ui is null) action();
        else _ui.Post(_ => action(), null);
    }
}
