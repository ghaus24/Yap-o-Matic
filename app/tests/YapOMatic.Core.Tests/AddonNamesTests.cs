using YapOMatic.Core;

namespace YapOMatic.Core.Tests;

public class AddonNamesTests : IDisposable
{
    // Layout as WoW writes SavedVariables.
    const string Saved = """
        YapOMaticDB = {
        ["channelWords"] = {
        ["names"] = "GUILD",
        ["guild"] = "GUILD",
        },
        ["names"] = {
        "Girthquake Tremor", -- [1]
        "Zoë \"Z\" Brightwind", -- [2]
        },
        ["nicknames"] = {
        ["girth"] = "Girthquake Tremor",
        ["big z"] = "Zoë \"Z\" Brightwind",
        },
        ["words"] = {
        "Bonesaws",
        },
        ["mode"] = "auto",
        }
        """;

    readonly string _flavor = Path.Combine(Path.GetTempPath(), "yapomatic-names-" + Guid.NewGuid(), "_forever_");

    [Fact]
    public void Parse_reads_names_and_both_sides_of_nicknames() =>
        Assert.Equal(
            ["Girthquake Tremor", "Zoë \"Z\" Brightwind", "girth", "Girthquake Tremor", "big z", "Zoë \"Z\" Brightwind", "Bonesaws"],
            AddonNames.Parse(Saved));

    [Fact]
    public void ParseCorrections_reads_the_pairs_and_the_slang()
    {
        var c = AddonNames.ParseCorrections("""
            YapOMaticDB = {
            ["corrections"] = {
            {
            "suck you buzz", -- [1]
            "succubus", -- [2]
            }, -- [1]
            {
            "lock \"tar\"", -- [1]
            "Lok'tar", -- [2]
            }, -- [2]
            },
            ["slang"] = {
            "BRD", -- [1]
            },
            }
            """);
        Assert.Equal([("suck you buzz", "succubus"), ("lock \"tar\"", "Lok'tar")], c.Pairs);
        Assert.Equal(["BRD"], c.Slang);
        Assert.Empty(AddonNames.ParseCorrections(Saved).Pairs);        // an older file without them
        Assert.Empty(AddonNames.ParseCorrections("not lua {").Slang);
    }

    [Fact]
    public void Parse_without_lists_is_empty() => Assert.Empty(AddonNames.Parse("YapOMaticDB = {\n[\"mode\"] = \"auto\",\n}\n"));

    [Fact]
    public void Read_merges_accounts_and_signature_tracks_writes()
    {
        Write("ACCOUNT1", Saved);
        Write("ACCOUNT2", "YapOMaticDB = {\n[\"names\"] = {\n\"Rexxar Beastly\", -- [1]\n},\n}\n");
        Assert.Equal(["Girthquake Tremor", "Zoë \"Z\" Brightwind", "girth", "big z", "Bonesaws", "Rexxar Beastly"], AddonNames.Read(_flavor));

        var before = AddonNames.Signature(_flavor);
        var f = Write("ACCOUNT2", "YapOMaticDB = {}\n");
        File.SetLastWriteTimeUtc(f, DateTime.UtcNow.AddMinutes(1));
        Assert.NotEqual(before, AddonNames.Signature(_flavor));
    }

    [Fact]
    public void Missing_wtf_folder_reads_nothing() => Assert.Empty(AddonNames.Read(_flavor));

    [Fact]
    public void Prompt_caps_extra_words()
    {
        var prompt = Transcriber.Prompt(Enumerable.Range(1, 100).Select(i => "Name" + i));
        Assert.Contains("Name25", prompt);
        Assert.DoesNotContain("Name26", prompt);
        Assert.Equal(Transcriber.BaseVocabulary, Transcriber.Prompt([]));
    }

    // A character's saved file, as WoW writes YapOMaticKnown.
    static string KnownFile(string friends, string guild) => $$"""
        YapOMaticKnown = {
        ["friends"] = {
        {{friends}}
        },
        ["guild"] = {
        {{guild}}
        },
        ["savedAt"] = 1762700000,
        }
        """;

    [Fact]
    public void ParseKnown_reads_friends_and_guild()
    {
        var k = AddonNames.ParseKnown(KnownFile("\"Girthquake Tremor\", -- [1]", "\"Thrall Earthen\", -- [1]\n\"Jaina Proud\", -- [2]"));
        Assert.Equal(["Girthquake Tremor"], k.Friends);
        Assert.Equal(["Thrall Earthen", "Jaina Proud"], k.Guild);
    }

    [Fact]
    public void ParseKnown_ignores_a_v0_8_0_file() =>
        Assert.Empty(AddonNames.ParseKnown("YapOMaticKnown = {\n[\"close\"] = {\n\"Rexxar Beastly\",\n},\n}\n").Friends);

    [Fact]
    public void ReadKnown_puts_the_last_character_first_and_keeps_each_name_once_friends_first()
    {
        var main = WriteCharacter("ACCOUNT1", "Realm", "Main", KnownFile("\"Rexxar Beastly\",", "\"Thrall Earthen\",\n\"Girthquake Tremor\","));
        var alt = WriteCharacter("ACCOUNT1", "Realm", "Alt", KnownFile("\"Girthquake Tremor\",", "\"Sylvanas Wind\","));
        File.SetLastWriteTimeUtc(main, DateTime.UtcNow.AddHours(-1));
        File.SetLastWriteTimeUtc(alt, DateTime.UtcNow);
        Write("ACCOUNT1", Saved); // the account file isn't a character file

        var k = AddonNames.ReadKnown(_flavor);
        Assert.Equal(["Girthquake Tremor", "Rexxar Beastly"], k.Friends);
        Assert.Equal(["Sylvanas Wind", "Thrall Earthen"], k.Guild);
    }

    [Fact]
    public void Signature_tracks_character_files_too()
    {
        Write("ACCOUNT1", Saved);
        var before = AddonNames.Signature(_flavor);
        WriteCharacter("ACCOUNT1", "Realm", "Main", KnownFile("", ""));
        Assert.NotEqual(before, AddonNames.Signature(_flavor));
    }

    [Fact]
    public void No_character_files_reads_empty_lists()
    {
        Write("ACCOUNT1", Saved);
        var k = AddonNames.ReadKnown(_flavor);
        Assert.Empty(k.Friends); Assert.Empty(k.Guild);
    }

    string WriteCharacter(string account, string realm, string character, string content)
    {
        var dir = Directory.CreateDirectory(Path.Combine(_flavor, "WTF", "Account", account, realm, character, "SavedVariables")).FullName;
        var path = Path.Combine(dir, "YapOMatic.lua");
        File.WriteAllText(path, content);
        return path;
    }

    string Write(string account, string content)
    {
        var dir = Directory.CreateDirectory(Path.Combine(_flavor, "WTF", "Account", account, "SavedVariables")).FullName;
        var path = Path.Combine(dir, "YapOMatic.lua");
        File.WriteAllText(path, content);
        return path;
    }

    public void Dispose()
    {
        var root = Path.GetDirectoryName(_flavor)!;
        if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
    }
}
