using System.Diagnostics;
using YapOMatic.Core;

namespace YapOMatic.Core.Tests;

public class AddonInstallerTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "yapomatic-addon-" + Guid.NewGuid());
    string Bundled => Path.Combine(_root, "app", "addon", "YapOMatic");
    string Flavor => Path.Combine(_root, "World of Warcraft", "_forever_");

    public AddonInstallerTests()
    {
        Directory.CreateDirectory(Bundled);
        File.WriteAllText(Path.Combine(Bundled, "YapOMatic.toc"), "## Interface: 16001\n## Title: Yap-o-Matic\n## Version: 0.2.0\nCore.lua\n");
        File.WriteAllText(Path.Combine(Bundled, "Core.lua"), "-- new");
        Directory.CreateDirectory(Path.Combine(Flavor, "Interface", "AddOns"));
    }

    [Fact]
    public void Installs_then_reports_up_to_date()
    {
        Assert.Equal(AddonState.NotInstalled, AddonInstaller.State(Bundled, Flavor));
        AddonInstaller.Install(Bundled, Flavor);
        Assert.Equal(AddonState.UpToDate, AddonInstaller.State(Bundled, Flavor));
        Assert.Equal("0.2.0", AddonInstaller.Version(AddonInstaller.Target(Flavor)));
    }

    [Fact]
    public void Old_copy_is_outdated_and_replaced_without_leftovers()
    {
        var target = AddonInstaller.Target(Flavor);
        Directory.CreateDirectory(target);
        File.WriteAllText(Path.Combine(target, "YapOMatic.toc"), "## Version: 0.1.0\n");
        File.WriteAllText(Path.Combine(target, "Removed.lua"), "-- gone in 0.2.0");
        Assert.Equal(AddonState.Outdated, AddonInstaller.State(Bundled, Flavor));
        AddonInstaller.Install(Bundled, Flavor);
        Assert.False(File.Exists(Path.Combine(target, "Removed.lua")));
        Assert.Equal("-- new", File.ReadAllText(Path.Combine(target, "Core.lua")));
    }

    [Fact]
    public void Newer_copy_is_left_alone()
    {
        // The CurseForge app updated the addon ahead of this app (docs/adr/0002, rule 3).
        var target = AddonInstaller.Target(Flavor);
        Directory.CreateDirectory(target);
        File.WriteAllText(Path.Combine(target, "YapOMatic.toc"), "## Version: 0.10.0\n## X-YapOMatic-Protocol: 1\n");
        Assert.Equal(AddonState.Newer, AddonInstaller.State(Bundled, Flavor)); // 0.10.0 > 0.2.0, compared as numbers
        Assert.False(AddonInstaller.BelowProtocol(Flavor));

        File.WriteAllText(Path.Combine(target, "YapOMatic.toc"), "## Version: 0.1.9\n");
        Assert.Equal(AddonState.Outdated, AddonInstaller.State(Bundled, Flavor));
    }

    [Fact]
    public void Protocol_is_read_from_the_installed_toc()
    {
        var target = AddonInstaller.Target(Flavor);
        Directory.CreateDirectory(target);
        File.WriteAllText(Path.Combine(target, "YapOMatic.toc"), "## Version: 9.0.0\n");
        Assert.Null(AddonInstaller.Protocol(target));
        Assert.True(AddonInstaller.BelowProtocol(Flavor)); // from before the protocol line: counts as 0
        File.WriteAllText(Path.Combine(target, "YapOMatic.toc"), "## Version: 9.0.0\n## X-YapOMatic-Protocol: 3\n");
        Assert.Equal(3, AddonInstaller.Protocol(target));
        Assert.False(AddonInstaller.BelowProtocol(Flavor));
    }

    [Fact]
    public void Shipped_addon_meets_the_apps_protocol()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(dir!.FullName, "addon", "YapOMatic", "YapOMatic.toc"))) dir = dir.Parent;
        var shipped = Path.Combine(dir.FullName, "addon", "YapOMatic");
        Assert.True(AddonInstaller.Protocol(shipped) >= AddonInstaller.MinProtocol, $"no protocol line, or too low, in {shipped}");
    }

    [Fact]
    public void Linked_folder_is_never_touched()
    {
        // A developer's junction to their checkout, like the one this project uses.
        var checkout = Path.Combine(_root, "checkout");
        Directory.CreateDirectory(checkout);
        File.WriteAllText(Path.Combine(checkout, "YapOMatic.toc"), "## Version: dev\n");
        var junction = Process.Start(new ProcessStartInfo("cmd", $"/c mklink /J \"{AddonInstaller.Target(Flavor)}\" \"{checkout}\"")
            { CreateNoWindow = true, UseShellExecute = false })!;
        junction.WaitForExit();
        Assert.Equal(0, junction.ExitCode);

        Assert.Equal(AddonState.Linked, AddonInstaller.State(Bundled, Flavor));
        Assert.Throws<InvalidOperationException>(() => AddonInstaller.Install(Bundled, Flavor));
        File.WriteAllText(Path.Combine(checkout, "YapOMatic.toc"), "## Title: Yap-o-Matic\n## Version: dev\n");
        Assert.False(AddonInstaller.Uninstall(Bundled, Flavor));
        Assert.True(AddonInstaller.IsLink(AddonInstaller.Target(Flavor)));
        Assert.Equal("## Title: Yap-o-Matic\n## Version: dev\n", File.ReadAllText(Path.Combine(checkout, "YapOMatic.toc")));
    }

    string AddOns => Path.Combine(Flavor, "Interface", "AddOns");

    [Fact]
    public void Uninstall_removes_only_this_addon()
    {
        // Other addons next to it, including one whose name starts the same.
        foreach (var other in new[] { "Chattynator", "YapOMaticExtras", "Blizzard_Stub" })
        {
            Directory.CreateDirectory(Path.Combine(AddOns, other));
            File.WriteAllText(Path.Combine(AddOns, other, other + ".toc"), "## Title: " + other);
            File.WriteAllText(Path.Combine(AddOns, other, "Core.lua"), "-- " + other);
        }
        Assert.False(AddonInstaller.Uninstall(Bundled, Flavor)); // not installed yet
        AddonInstaller.Install(Bundled, Flavor);

        Assert.True(AddonInstaller.Uninstall(Bundled, Flavor));
        Assert.False(Directory.Exists(AddonInstaller.Target(Flavor)));
        foreach (var other in new[] { "Chattynator", "YapOMaticExtras", "Blizzard_Stub" })
        {
            Assert.True(File.Exists(Path.Combine(AddOns, other, other + ".toc")));
            Assert.Equal("-- " + other, File.ReadAllText(Path.Combine(AddOns, other, "Core.lua")));
        }
    }

    [Fact]
    public void Uninstall_keeps_files_it_did_not_ship()
    {
        AddonInstaller.Install(Bundled, Flavor);
        var target = AddonInstaller.Target(Flavor);
        File.WriteAllText(Path.Combine(target, "MyNotes.txt"), "mine");
        Directory.CreateDirectory(Path.Combine(target, "Extra"));
        File.WriteAllText(Path.Combine(target, "Extra", "x.lua"), "-- mine");

        Assert.True(AddonInstaller.Uninstall(Bundled, Flavor));
        Assert.False(File.Exists(Path.Combine(target, "Core.lua")));
        Assert.False(File.Exists(Path.Combine(target, "YapOMatic.toc")));
        Assert.Equal("mine", File.ReadAllText(Path.Combine(target, "MyNotes.txt")));
        Assert.Equal("-- mine", File.ReadAllText(Path.Combine(target, "Extra", "x.lua")));
    }

    [Fact]
    public void Uninstall_leaves_a_different_addon_with_the_same_folder_name()
    {
        var target = AddonInstaller.Target(Flavor);
        Directory.CreateDirectory(target);
        File.WriteAllText(Path.Combine(target, "YapOMatic.toc"), "## Title: Someone else's YapOMatic\n");
        File.WriteAllText(Path.Combine(target, "Core.lua"), "-- theirs");

        Assert.False(AddonInstaller.Uninstall(Bundled, Flavor));
        Assert.Equal("-- theirs", File.ReadAllText(Path.Combine(target, "Core.lua")));
        Assert.True(File.Exists(Path.Combine(target, "YapOMatic.toc")));
    }

    [Fact]
    public void Install_carries_over_an_old_WoW_Dictate_install()
    {
        var old = Path.Combine(AddOns, "WowDictate");
        Directory.CreateDirectory(old);
        File.WriteAllText(Path.Combine(old, "WowDictate.toc"), "## Title: WoW Dictate\n## Version: 0.14.3\n");
        var account = Path.Combine(Flavor, "WTF", "Account", "ACC", "SavedVariables");
        var character = Path.Combine(Flavor, "WTF", "Account", "ACC", "Realm", "Char", "SavedVariables");
        var kept = Path.Combine(Flavor, "WTF", "Account", "OTHER", "SavedVariables");
        foreach (var d in new[] { account, character, kept }) Directory.CreateDirectory(d);
        File.WriteAllText(Path.Combine(account, "WowDictate.lua"), "\nWowDictateDB = {\n[\"note\"] = \"WowDictateDB stays here\",\n}\nWowDictateDebug = {\n}\n");
        File.WriteAllText(Path.Combine(character, "WowDictate.lua"), "\nWowDictateKnown = {\n}\n");
        File.WriteAllText(Path.Combine(kept, "WowDictate.lua"), "\nWowDictateDB = {\n}\n");
        File.WriteAllText(Path.Combine(kept, "YapOMatic.lua"), "-- already here");

        AddonInstaller.Install(Bundled, Flavor);

        Assert.False(Directory.Exists(old));
        Assert.Equal("\nYapOMaticDB = {\n[\"note\"] = \"WowDictateDB stays here\",\n}\nYapOMaticDebug = {\n}\n", File.ReadAllText(Path.Combine(account, "YapOMatic.lua")));
        Assert.Equal("\nYapOMaticKnown = {\n}\n", File.ReadAllText(Path.Combine(character, "YapOMatic.lua")));
        Assert.Equal("-- already here", File.ReadAllText(Path.Combine(kept, "YapOMatic.lua")));
        Assert.True(File.Exists(Path.Combine(account, "WowDictate.lua")));
    }

    [Fact]
    public void Install_leaves_a_different_addon_called_WowDictate()
    {
        var old = Path.Combine(AddOns, "WowDictate");
        Directory.CreateDirectory(old);
        File.WriteAllText(Path.Combine(old, "WowDictate.toc"), "## Title: Not ours\n");
        AddonInstaller.Install(Bundled, Flavor);
        Assert.True(File.Exists(Path.Combine(old, "WowDictate.toc")));
    }

    [Fact]
    public void Old_folder_moves_only_when_the_new_one_is_not_there()
    {
        var current = Path.Combine(_root, "data", "YapOMatic");
        Directory.CreateDirectory(OldName.Sibling(current));
        File.WriteAllText(Path.Combine(OldName.Sibling(current), "config.json"), "{}");
        Assert.True(OldName.MoveFolder(current));
        Assert.Equal("{}", File.ReadAllText(Path.Combine(current, "config.json")));
        Assert.False(OldName.MoveFolder(current)); // nothing left to move

        Directory.CreateDirectory(OldName.Sibling(current));
        Assert.False(OldName.MoveFolder(current)); // both exist: left alone
        Assert.True(Directory.Exists(OldName.Sibling(current)));
    }

    public void Dispose()
    {
        var link = AddonInstaller.Target(Flavor);
        if (AddonInstaller.IsLink(link)) Directory.Delete(link); // removes the link only
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }
}
