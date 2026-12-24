using YapOMatic.Core;

namespace YapOMatic.Core.Tests;

public class UpdateStatusTests
{
    [Fact]
    public void Every_stage_has_a_line_of_its_own()
    {
        foreach (var automatic in new[] { true, false })
        {
            var lines = Enum.GetValues<UpdateStage>().Select(s => new UpdateStatus(s, "9.9.9", 40, DateTime.Now).Describe(automatic)).ToList();
            Assert.All(lines, l => Assert.NotEmpty(l));
            Assert.Equal(lines.Count, lines.Distinct().Count());
        }
    }

    [Fact]
    public void A_downloaded_update_only_promises_to_install_itself_when_it_will()
    {
        var ready = new UpdateStatus(UpdateStage.Ready, "9.9.9");
        Assert.Contains("It installs once", ready.Describe(automatic: true));
        Assert.DoesNotContain("It installs", ready.Describe(automatic: false));
        Assert.Contains("Click Install", ready.Describe(automatic: false));
    }

    [Fact]
    public void Updates_are_automatic_unless_turned_off()
    {
        var path = Path.Combine(Path.GetTempPath(), $"yom-{Guid.NewGuid():N}.json");
        try
        {
            // A file from before the setting existed.
            File.WriteAllText(path, """{ "Hotkey": "Ctrl+Shift+D" }""");
            Assert.True(SettingsStore.TryLoad(path)!.AutoUpdate);
            SettingsStore.Save(path, new DictationSettings { AutoUpdate = false });
            Assert.False(SettingsStore.LoadOrCreate(path).AutoUpdate);
        }
        finally { File.Delete(path); }
    }
}
