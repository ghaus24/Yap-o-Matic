namespace YapOMatic.Core.Tests;

public class OpenChatKeyTests
{
    const string High = "ALT-CTRL-SHIFT-F22", Key = "ALT-CTRL-SHIFT-F7";

    [Theory]
    [InlineData(High, true, true, true, 0x85u)]
    [InlineData("ALT-CTRL-SHIFT-F7", true, true, true, 0x76u)]
    [InlineData("CTRL-SHIFT-F13", true, false, true, 0x7Cu)]
    [InlineData("F24", false, false, false, 0x87u)]
    public void Parses_WoW_binding_names(string binding, bool ctrl, bool alt, bool shift, uint vk) =>
        Assert.Equal(new OpenChatKey(ctrl, alt, shift, vk, binding), OpenChatKey.Parse(binding));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("ALT-CTRL-SHIFT-F25")]
    [InlineData("ALT-CTRL-SHIFT-F0")]
    [InlineData("ALT-CTRL-SHIFT-ENTER")]
    [InlineData("META-F22")]
    [InlineData("ALT-CTRL-SHIFT-")]
    public void Refuses_what_it_wouldnt_press(string? binding) => Assert.Null(OpenChatKey.Parse(binding));

    [Fact]
    public void Key_once_the_addon_saved_one()
    {
        var (how, key, _) = OpenChatKey.Choose(Key, "PushToMute", 0x7C);
        Assert.Equal(ChatOpening.Key, how);
        Assert.Equal(0x76u, key!.VirtualKey);
    }

    // WoW's key bindings never see an F13-F24 key the app presses, so 0.31.3's F22, still on disk until
    // the next /reload, would open nothing: Enter until the addon has saved its F7.
    [Fact]
    public void Enter_for_a_key_WoW_wont_see()
    {
        var (how, key, why) = OpenChatKey.Choose(High, "PushToMute", 0x7C);
        Assert.Equal(ChatOpening.Enter, how);
        Assert.Null(key);
        Assert.Contains("/reload", why);
    }

    [Theory]
    [InlineData(null)]                  // an addon from before 0.31.3, not loaded yet, or /yom openkey off
    [InlineData("ALT-CTRL-SHIFT-ENTER")] // not one the app presses
    public void Enter_without_a_key(string? saved) =>
        Assert.Equal(ChatOpening.Enter, OpenChatKey.Choose(saved, "PushToMute", 0x7C).How);

    [Theory]
    [InlineData("PushToMute")]
    public void Enter_when_the_key_is_the_Discord_key(string mode)
    {
        var (how, key, why) = OpenChatKey.Choose(Key, mode, 0x76);
        Assert.Equal(ChatOpening.Enter, how);
        Assert.Null(key);
        Assert.Contains("Discord", why);
    }

    [Fact]
    public void The_Discord_key_doesnt_matter_with_Discord_off() =>
        Assert.Equal(ChatOpening.Key, OpenChatKey.Choose(Key, "Off", 0x76).How);

    [Fact]
    public void Reads_the_saved_data()
    {
        const string lua = """
            YapOMaticDB = {
            ["mode"] = "auto",
            ["openKey"] = "ALT-CTRL-SHIFT-F22",
            ["openKeyAt"] = 1763500000,
            ["openKeyWorks"] = "ALT-CTRL-SHIFT-F22",
            ["names"] = {
            "Jaina Proudmoore",
            },
            }
            YapOMaticDebug = {
            ["log"] = {
            },
            }
            """;
        Assert.Equal(High, OpenChatKey.ParseSaved(lua));
        Assert.Null(OpenChatKey.ParseSaved("YapOMaticDB = {\n[\"mode\"] = \"auto\",\n}\n"));
        Assert.Null(OpenChatKey.ParseSaved("YapOMaticDB = {"));
    }

    [Fact]
    public void Reads_the_account_file_written_last()
    {
        var flavor = Directory.CreateTempSubdirectory("yom-openkey-");
        try
        {
            void Account(string name, string key, DateTime written)
            {
                var dir = Directory.CreateDirectory(Path.Combine(flavor.FullName, "WTF", "Account", name, "SavedVariables"));
                var file = Path.Combine(dir.FullName, "YapOMatic.lua");
                File.WriteAllText(file, $"YapOMaticDB = {{\n[\"openKey\"] = \"{key}\",\n}}\n");
                File.SetLastWriteTimeUtc(file, written);
            }
            Account("OLD", "ALT-CTRL-SHIFT-F7", DateTime.UtcNow.AddDays(-1));
            Account("NEW", High, DateTime.UtcNow);
            Assert.Equal(High, OpenChatKey.Read(flavor.FullName));
            Assert.Null(OpenChatKey.Read(Path.Combine(flavor.FullName, "nothing")));
        }
        finally { flavor.Delete(recursive: true); }
    }
}
