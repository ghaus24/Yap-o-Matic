namespace YapOMatic.Core.Tests;

/// <summary>What a dictation would become in chat, by all of the addon's text logic (AddonLua.InChat).</summary>
public class AddonInChatTests
{
    static readonly string[] Names = ["Thrall Durotan", "Jaina Proudmoore"];

    [Fact]
    public void A_misheard_channel_word_and_name_still_reach_the_right_place()
    {
        var lua = AddonLua.FromRepo();
        Assert.Equal(("message", "GUILD", "hello there"), lua.InChat("Gild, hello there.", Names));
        Assert.Equal(("message", "WHISPER:Thrall Durotan", "on my way"), lua.InChat("Whisper Thral, on my way.", Names));
        Assert.Equal(("message", "PARTY", "ask Jaina"), lua.InChat("Party, ask Jayna.", Names)); // a name fixed in the message
        // What was said and what a worse engine heard come to the same in chat.
        Assert.Equal(lua.InChat("Guild, hello there", Names), lua.InChat("Gild. hello there.", Names));
    }

    [Fact]
    public void Nothing_is_sent_without_a_channel_word_or_after_cancel()
    {
        var lua = AddonLua.FromRepo();
        Assert.Equal("error", lua.InChat("hello there", Names).Kind);
        Assert.Equal("cancel", lua.InChat("Guild, hello, never mind", Names).Kind);
    }

    [Fact]
    public void The_players_saved_settings_replace_the_defaults_only_when_asked()
    {
        var lua = AddonLua.FromRepo();
        Assert.False(lua.UseSaved("SomethingElse = {}"));
        Assert.True(lua.UseSaved("""
            YapOMaticDB = {
              ["corrections"] = { { "suck you buzz", "succubus" } },
              ["channelWords"] = { ["group"] = "PARTY", ["guild"] = "GUILD" },
              ["names"] = { "Sylvanas Windrunner" },
            }
            """));
        Assert.Equal(("message", "PARTY", "my succubus died"), lua.InChat("Group, my suck you buzz died.", Names, saved: true));
        Assert.Equal("error", lua.InChat("Group, my suck you buzz died.", Names).Kind); // "group" isn't a default channel word
        Assert.Equal(["Sylvanas Windrunner"], lua.SavedNames());
        // A setting the saved file doesn't have is the default: the final period still goes.
        Assert.Equal("hello", lua.InChat("Guild, hello.", Names, saved: true).Text);
    }
}
