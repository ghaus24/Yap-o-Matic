namespace YapOMatic.Core;

public enum UpdateStage
{
    /// <summary>A copy the installer didn't put here (a dev build): it never updates.</summary>
    NotInstalled,
    /// <summary>No check since the app started.</summary>
    NotChecked,
    Checking,
    UpToDate,
    Downloading,
    /// <summary>Downloaded, waiting to be installed.</summary>
    Ready,
    /// <summary>The feed couldn't be reached: offline, or GitHub down.</summary>
    Offline,
    Failed,
}

/// <summary>Where updating stands, and how the Settings window says it.</summary>
/// <param name="Version">The newer version, while it's downloading or ready.</param>
/// <param name="Percent">How much of it is downloaded.</param>
/// <param name="At">When the last check ended.</param>
public sealed record UpdateStatus(UpdateStage Stage, string? Version = null, int Percent = 0, DateTime? At = null)
{
    public bool Busy => Stage is UpdateStage.Checking or UpdateStage.Downloading;

    /// <summary>One line for the player.</summary>
    /// <param name="automatic">Updates install by themselves (<see cref="DictationSettings.AutoUpdate"/>).</param>
    public string Describe(bool automatic) => Stage switch
    {
        UpdateStage.NotInstalled => "This copy didn't come from the installer, so it doesn't update.",
        UpdateStage.NotChecked => automatic ? "Checks a minute after starting, then every few hours." : "Not checked since Yap-o-Matic started.",
        UpdateStage.Checking => "Checking for updates…",
        UpdateStage.UpToDate => $"You have the latest version. Checked at {At:t}.",
        UpdateStage.Downloading => $"Downloading version {Version} ({Percent}%)…",
        UpdateStage.Ready => automatic
            ? $"Version {Version} is downloaded. It installs once WoW and this window are closed, or click Install to restart into it now."
            : $"Version {Version} is downloaded. Click Install: Yap-o-Matic restarts, which takes a few seconds.",
        UpdateStage.Offline => $"Couldn't reach GitHub at {At:t}. Check your internet connection.",
        _ => $"The check at {At:t} went wrong. The log on this page says why.",
    };
}
