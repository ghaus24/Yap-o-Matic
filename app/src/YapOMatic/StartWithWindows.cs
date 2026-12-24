using Microsoft.Win32;

namespace YapOMatic;

/// <summary>The per-user Run key entry that starts the app at sign-in. The registry is the source of truth.</summary>
static class StartWithWindows
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string Name = "YapOMatic";

    /// <summary>
    /// The entry from when this was WoW Dictate points at the old exe: replace it with ours. So does an
    /// entry for an exe that's gone, as after the installer moved the app out of its "WoW Dictate" folder.
    /// </summary>
    public static void CarryOverOldName()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
        if (key is null) return;
        var old = key.GetValue(Core.OldName.Name) != null;
        if (old) key.DeleteValue(Core.OldName.Name, throwOnMissingValue: false);
        if (old || key.GetValue(Name) is string s && !File.Exists(s.Trim('"'))) key.SetValue(Name, Command);
    }

    static string Command => $"\"{Environment.ProcessPath}\"";

    /// <summary>There's an entry under our name, whichever copy of the app it starts.</summary>
    public static bool Present
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(Name) != null;
        }
    }

    public static bool Enabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(Name) is string s && s.Equals(Command, StringComparison.OrdinalIgnoreCase);
        }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) key.SetValue(Name, Command);
            else key.DeleteValue(Name, throwOnMissingValue: false);
        }
    }
}
