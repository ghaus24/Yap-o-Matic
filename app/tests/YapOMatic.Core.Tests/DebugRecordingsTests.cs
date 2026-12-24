using YapOMatic.Core;

namespace YapOMatic.Core.Tests;

public class DebugRecordingsTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "yapomatic-debug-" + Guid.NewGuid());

    // As WoW writes the account file with the debug log in it.
    const string Saved = """
        YapOMaticDB = {
        ["mode"] = "confirm",
        }
        YapOMaticDebug = {
        ["log"] = {
        {
        ["heard"] = "Guild, check this toe",
        ["mode"] = "confirm",
        ["at"] = 1762700000,
        ["prefix"] = "Guild,",
        ["suffix"] = "",
        ["shown"] = "check this toe",
        ["sent"] = "check this too",
        ["target"] = "GUILD",
        ["result"] = "sent",
        }, -- [1]
        {
        ["heard"] = "Whisper Gromish, \"hi\"",
        ["mode"] = "auto",
        ["at"] = 1762700060,
        ["name"] = "Gromish -> Gromash Ironhand",
        ["fix"] = "Whisper Gromash, \"hi\"",
        }, -- [2]
        },
        }
        """;

    [Fact]
    public void ParseDebugLog_reads_the_entries()
    {
        var log = AddonNames.ParseDebugLog(Saved);
        Assert.Equal(2, log.Count);
        Assert.Equal(new AddonNames.DebugLogEntry(1762700000, "Guild, check this toe", "confirm", "GUILD", "Guild,", "", "check this toe",
            "check this too", "sent", null, null), log[0]);
        Assert.Equal("Whisper Gromash, \"hi\"", log[1].Fix);
        Assert.Equal("Gromish -> Gromash Ironhand", log[1].Name);
    }

    [Fact]
    public void ParseDebugLog_reads_the_addon_decisions()
    {
        var e = Assert.Single(AddonNames.ParseDebugLog("""
            YapOMaticDebug = {
            ["log"] = {
            {
            ["heard"] = "Whisper Gromish, hi",
            ["at"] = 1762700000,
            ["channel"] = "said",
            ["whisperWord"] = "Gromish,",
            ["candidates"] = {
            {
            ["name"] = "Gromash Ironhand",
            ["d"] = 1,
            ["from"] = "channel",
            }, -- [1]
            {
            ["name"] = "Grom Stone",
            ["d"] = 3,
            }, -- [2]
            },
            ["fixes"] = "Rexar -> Rexxar",
            ["known"] = "friend 2, guild 40",
            }, -- [1]
            },
            }
            """));
        Assert.Equal("said", e.Channel);
        Assert.Equal("Gromish,", e.WhisperWord);
        Assert.Equal([new("Gromash Ironhand", 1, "channel"), new AddonNames.Candidate("Grom Stone", 3, null)], e.Candidates!);
        Assert.Equal("Rexar -> Rexxar", e.Fixes);
        Assert.Equal("friend 2, guild 40", e.Known);
    }

    static DebugRecord Whisper(string typed, string source, string? truth, string? target, params AddonNames.Candidate[] candidates) => new()
    {
        Typed = typed,
        Label = new DebugLabel
        {
            Source = source, Truth = truth, Target = target, WhisperWord = typed.Split(' ')[1],
            Candidates = [.. candidates], Ties = target is null ? "A / B" : null,
        },
    };

    [Fact]
    public void WhisperCause_says_whether_it_was_heard_matched_or_known()
    {
        AddonNames.Candidate gromash = new("Gromash Ironhand", 1, "channel");
        Assert.Equal("right", DebugRecordings.WhisperCause(Whisper("Whisper Gromash, hi", "confirm", "Whisper Gromash, hi", "WHISPER:Gromash Ironhand", gromash)));
        Assert.Equal("misheard, fixed by name matching",
            DebugRecordings.WhisperCause(Whisper("Whisper Gromish, hi", "confirm", "Whisper Gromish, hi", "WHISPER:Gromash Ironhand", gromash)));
        Assert.Equal("misheard, but matched someone else: Gromash Ironhand was candidate #2 (distance 1, channel)",
            DebugRecordings.WhisperCause(Whisper("Tell Gromish, hi", "fix", "Tell Gromash, hi", "WHISPER:Grim Stone", new("Grim Stone", 1, "guild"), gromash)));
        Assert.Equal("heard right, but tied: Gromash Ironhand was candidate #1 (distance 1, channel)",
            DebugRecordings.WhisperCause(Whisper("Whisper Gromash, hi", "fix", "Whisper Gromash, hi", null, gromash)));
        Assert.Equal("misheard, and the name wasn't among the 1 closest known names",
            DebugRecordings.WhisperCause(Whisper("Whisper Zavius, hi", "fix", "Whisper Xavius, hi", "WHISPER:Zavius", gromash)));
        Assert.Null(DebugRecordings.WhisperCause(new DebugRecord { Typed = "Guild, hi", Label = new DebugLabel { Source = "fix", Truth = "Guild, hi" } }));
    }

    [Fact]
    public void ParseDebugLog_reads_a_whisper_test()
    {
        var e = Assert.Single(AddonNames.ParseDebugLog("""
            YapOMaticDebug = {
            ["log"] = {
            {
            ["heard"] = "Whisper how we, test",
            ["at"] = 1762700000,
            ["mode"] = "confirm",
            ["result"] = "discarded",
            ["target"] = "WHISPER:Cow Pie",
            ["targetName"] = "Howie Doodle",
            ["meant"] = "Howie Doodle",
            ["names"] = {
            "Howie Doodle", -- [1]
            "Cow Pie", -- [2]
            },
            ["namesFrom"] = {
            "target", -- [1]
            "channel", -- [2]
            },
            }, -- [1]
            },
            }
            """));
        Assert.Equal("Howie Doodle", e.TargetName);
        Assert.Equal("Howie Doodle", e.Meant);
        Assert.Equal([new("Howie Doodle", "target"), new AddonNames.KnownName("Cow Pie", "channel")], e.Names!);

        var label = DebugRecordings.Label(e with { WhisperWord = "how" });
        Assert.Null(label.Truth); // the name only: no right answer for the words
        Assert.Equal("Howie Doodle", label.Meant);
        Assert.Equal(2, label.Names!.Count);
        label.Candidates = [new("Cow Pie", 1, "channel"), new("Howie Doodle", 2, "target")];
        Assert.Equal("misheard, but matched someone else: Howie Doodle was candidate #2 (distance 2, target)",
            DebugRecordings.WhisperCause(new DebugRecord { Typed = "Whisper how we, test", Label = label }));
    }

    [Fact]
    public void ParseDebugLog_without_a_log_or_with_broken_lua_is_empty()
    {
        Assert.Empty(AddonNames.ParseDebugLog("YapOMaticDB = {\n}\n"));
        Assert.Empty(AddonNames.ParseDebugLog("YapOMaticDebug = { [\"log\"] = {"));
    }

    static AddonNames.DebugLogEntry Entry(string heard, string mode = "auto", string? shown = null, string? sent = null,
        string? prefix = null, string? suffix = null, string? fix = null, long at = 1762700000) =>
        new(at, heard, mode, "GUILD", prefix, suffix, shown, sent, "sent", null, fix);

    [Fact]
    public void Label_prefers_a_fix_then_confirm_sends()
    {
        Assert.Equal(("Guild, what I said", "fix"), Pair(DebugRecordings.Label(Entry("Guild, what I sad", fix: " Guild, what I said "))));
        Assert.Equal(("Guild, all good", "confirm"), Pair(DebugRecordings.Label(Entry("Guild, all good", "confirm", "all good", "all good"))));
        Assert.Equal(("Guild, check this too send it", "confirm-edited"),
            Pair(DebugRecordings.Label(Entry("Guild, check this toe send it", "confirm", "check this toe", "check this too", "Guild,", "send it"))));
        var auto = DebugRecordings.Label(Entry("Guild, sent as heard", sent: "sent as heard"));
        Assert.Null(auto.Truth); // auto mode without a fix: only the outcome is known
        Assert.Equal("GUILD", auto.Target);
    }

    static (string?, string?) Pair(DebugLabel l) => (l.Truth, l.Source);

    static DebugRecord Record(DateTime at, string? typed) =>
        new() { At = at, Engine = "Parakeet", Hints = ["Gromash Ironhand"], Heard = typed ?? "", Text = typed ?? "", Typed = typed, Ok = typed is not null };

    [Fact]
    public void Save_and_load_round_trip_the_clip_and_record()
    {
        var at = DateTime.UtcNow;
        var path = DebugRecordings.Save(_dir, [0f, 0.5f, -0.5f], Record(at, "Guild, hi"));
        var r = Assert.Single(DebugRecordings.Load(_dir));
        Assert.Equal(path, r.Path);
        Assert.Equal(["Gromash Ironhand"], r.Hints);
        Assert.Equal(at, r.At);
        Assert.Null(r.Shadows);
        var clip = DebugRecordings.ReadWav(r.WavPath);
        Assert.Equal(3, clip.Length);
        Assert.Equal(0.5f, clip[1], 3);
    }

    [Fact]
    public void Save_keeps_the_background_engines_results()
    {
        var rec = Record(DateTime.UtcNow, "Guild, hi");
        rec.Shadows =
        [
            new DebugShadow { Engine = "Whisper", Backend = "Cuda", Text = "Guild, high", TranscribeMs = 140 },
            new DebugShadow { Engine = "Whisper beam 5", Backend = "Cuda", Text = "Guild, hi", TranscribeMs = 160 },
        ];
        var path = DebugRecordings.Save(_dir, [0f], rec);
        Assert.DoesNotContain("\"Shadow\":", File.ReadAllText(path));
        var r = Assert.Single(DebugRecordings.Load(_dir));
        Assert.Equal([("Whisper", "Guild, high", 140L), ("Whisper beam 5", "Guild, hi", 160L)],
            r.Shadows!.Select(s => (s.Engine, s.Text, s.TranscribeMs)));
    }

    [Fact]
    public void Load_reads_the_single_background_engine_of_an_older_recording()
    {
        var path = DebugRecordings.Save(_dir, [0f], Record(DateTime.UtcNow, "Guild, hi"));
        var json = File.ReadAllText(path);
        File.WriteAllText(path, json[..json.LastIndexOf('}')] + ", \"Shadow\": { \"Engine\": \"Whisper\", \"Text\": \"Guild, high\" } }");
        var r = Assert.Single(DebugRecordings.Load(_dir));
        Assert.Equal(("Whisper", "Guild, high"), (Assert.Single(r.Shadows!).Engine, r.Shadows![0].Text));
    }

    [Fact]
    public void ApplyAddonLog_labels_the_recording_it_received_within_two_minutes()
    {
        var at = DateTimeOffset.FromUnixTimeSeconds(1762700000).UtcDateTime;
        DebugRecordings.Save(_dir, [0f], Record(at.AddSeconds(-1), "Guild, check this toe"));
        DebugRecordings.Save(_dir, [0f], Record(at.AddMinutes(-10), "Guild, check this toe")); // an older, identical one
        DebugRecordings.Save(_dir, [0f], Record(at.AddSeconds(5), null));                     // never reached WoW

        var e = Entry("guild  check this toe", "confirm", "check this toe", "check this too", "Guild,", "");
        Assert.Equal(1, DebugRecordings.ApplyAddonLog(_dir, [e]));
        Assert.Equal(0, DebugRecordings.ApplyAddonLog(_dir, [e])); // already labelled the same way

        var byTime = DebugRecordings.Load(_dir).ToDictionary(r => r.At);
        Assert.Equal("Guild, check this too", byTime[at.AddSeconds(-1)].Label?.Truth);
        Assert.Null(byTime[at.AddMinutes(-10)].Label);
    }

    [Fact]
    public void A_right_answer_set_in_review_outlasts_the_addon_log()
    {
        var at = DateTimeOffset.FromUnixTimeSeconds(1762700000).UtcDateTime;
        DebugRecordings.Save(_dir, [0f], Record(at, "Guild, check this toe"));
        var e = Entry("Guild, check this toe", "confirm", "check this toe", "check this too", "Guild,", "");
        DebugRecordings.ApplyAddonLog(_dir, [e]);

        DebugRecordings.SetTruth(DebugRecordings.Load(_dir)[0], " Guild, check this, too ");
        DebugRecordings.ApplyAddonLog(_dir, [e with { Result = "sent again" }]); // the log changed since
        var label = DebugRecordings.Load(_dir)[0].Label!;
        Assert.Equal(("Guild, check this, too", "review"), (label.Truth, label.Source));
        Assert.Equal("sent again", label.AddonResult); // what the addon did is still kept up to date

        DebugRecordings.SetTruth(DebugRecordings.Load(_dir)[0], "");
        Assert.Null(DebugRecordings.Load(_dir)[0].Label!.Truth);
        DebugRecordings.ApplyAddonLog(_dir, [e]);
        Assert.Equal("confirm-edited", DebugRecordings.Load(_dir)[0].Label!.Source); // cleared: the addon's answer is back
    }

    [Fact]
    public void A_recording_marked_unusable_has_no_right_answer_until_one_is_set()
    {
        var at = DateTimeOffset.FromUnixTimeSeconds(1762700000).UtcDateTime;
        DebugRecordings.Save(_dir, [0f], Record(at, "Guild, check this toe"));
        var e = Entry("Guild, check this toe", "confirm", "check this toe", "check this too", "Guild,", "");
        DebugRecordings.ApplyAddonLog(_dir, [e]);

        DebugRecordings.SetUnusable(DebugRecordings.Load(_dir)[0], true);
        DebugRecordings.ApplyAddonLog(_dir, [e with { Result = "sent again" }]);
        var label = DebugRecordings.Load(_dir)[0].Label!;
        Assert.Null(label.Truth); // the log doesn't answer for it
        Assert.True(label.Unusable);
        Assert.Equal("sent again", label.AddonResult);

        DebugRecordings.SetTruth(DebugRecordings.Load(_dir)[0], "Guild, check this too");
        Assert.Null(DebugRecordings.Load(_dir)[0].Label!.Unusable); // an answer makes it usable

        DebugRecordings.SetUnusable(DebugRecordings.Load(_dir)[0], true);
        DebugRecordings.SetUnusable(DebugRecordings.Load(_dir)[0], false);
        DebugRecordings.ApplyAddonLog(_dir, [e]);
        Assert.Equal("confirm-edited", DebugRecordings.Load(_dir)[0].Label!.Source); // unmarked: the addon's answer is back
    }

    [Fact]
    public void The_retired_keep_settings_leave_the_file_quietly()
    {
        var path = Path.Combine(Directory.CreateDirectory(_dir).FullName, "config.json");
        File.WriteAllText(path, """{ "DebugRecordings": true, "DebugKeepClips": 100, "debugKeepDays": 7, "Typo": 1 }""");
        var s = SettingsStore.LoadOrCreate(path);
        Assert.True(s.DebugRecordings);
        Assert.Equal(["Typo"], s.Unknown!.Keys); // only a real unknown name is reported
        Assert.DoesNotContain("KeepClips", File.ReadAllText(path));
    }

    [Fact]
    public void Toggle_Mute_loads_as_Push_to_Mute()
    {
        var path = Path.Combine(Directory.CreateDirectory(_dir).FullName, "config.json");
        File.WriteAllText(path, """{ "DiscordMode": "ToggleMute" }""");
        Assert.Equal("PushToMute", SettingsStore.TryLoad(path)!.DiscordMode);
        Assert.Equal("PushToMute", SettingsStore.LoadOrCreate(path).DiscordMode);
        Assert.Contains("\"PushToMute\"", File.ReadAllText(path));
    }

    [Fact]
    public void Dev_settings_stay_out_of_the_file_until_set()
    {
        var path = Path.Combine(_dir, "config.json");
        SettingsStore.Save(path, new DictationSettings());
        Assert.DoesNotContain("Debug", File.ReadAllText(path));
        SettingsStore.Save(path, new DictationSettings { DebugRecordings = true, DebugShadowEngine = true });
        Assert.Contains("\"DebugRecordings\": true", File.ReadAllText(path));
        Assert.Contains("\"DebugShadowEngine\": true", File.ReadAllText(path));
        Assert.True(SettingsStore.LoadOrCreate(path).DebugRecordings);
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }
}
