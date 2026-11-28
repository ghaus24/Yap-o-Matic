namespace YapOMatic.Core.Tests;

/// <summary>What reached chat against the right answer, from what the addon's debug log kept.</summary>
public class ChatResultTests
{
    static readonly AddonLua Lua = AddonLua.FromRepo();

    static ChatVerdict? Verdict(string truth, string? target, string? sent, string? result = "sent", string source = "review", bool ok = true) =>
        ChatResult.Of(new DebugRecord
        {
            Ok = ok, Result = ok ? "typed into WoW" : "WoW isn't running",
            Label = new DebugLabel { Truth = truth, Source = source, Target = target, Sent = sent, AddonResult = result },
        }, Lua)?.Verdict;

    [Fact]
    public void Right_place_and_words_is_right_whatever_the_capitals_and_period()
    {
        Assert.Equal(ChatVerdict.Right, Verdict("Party, now we believe you.", "PARTY", "now we believe you"));
        Assert.Equal(ChatVerdict.Right, Verdict("Reply, on my way", "WHISPER:Thrall", "on my way")); // whoever whispered last
    }

    [Fact]
    public void Other_words_or_another_channel_are_wrong()
    {
        Assert.Equal(ChatVerdict.WrongText, Verdict("Guild, welcome Jaina", "GUILD", "welcome China"));
        Assert.Equal(ChatVerdict.WrongPlace, Verdict("Guild, hello", "PARTY", "hello"));
        Assert.Equal(ChatVerdict.WrongPlace, Verdict("hello there", "GUILD", "there")); // no channel word said, yet it went out
    }

    [Fact]
    public void A_whisper_is_right_when_the_name_said_is_the_one_it_went_to()
    {
        Assert.Equal(ChatVerdict.Right, Verdict("Whisper Thral, hi there", "WHISPER:Thrall Durotan", "hi there"));  // a near spelling
        Assert.Equal(ChatVerdict.Right, Verdict("Whisper Thrall Durotan hi there", "WHISPER:Thrall Durotan", "hi there")); // the surname isn't message
        Assert.Equal(ChatVerdict.WrongPlace, Verdict("Whisper Thrall, hi there", "WHISPER:Jaina", "hi there"));
        // Accepted in the confirm box, which showed whom it was for.
        Assert.Equal(ChatVerdict.Right, Verdict("Whisper Boss, hi there", "WHISPER:Thrall", "hi there", source: "confirm"));
    }

    [Fact]
    public void Nothing_sent_is_not_sent_and_no_log_is_not_known()
    {
        Assert.Equal(ChatVerdict.NotSent, Verdict("Party, hello", null, null, "You're not in a party."));
        Assert.Equal(ChatVerdict.NotSent, Verdict("Party, hello", "PARTY", null, "discarded"));
        Assert.Equal(ChatVerdict.NotSent, Verdict("Party, hello", null, null, null, ok: false));
        Assert.Equal(ChatVerdict.Unknown, Verdict("Slash dance.", null, null, null));
        Assert.Null(ChatResult.Of(new DebugRecord { Ok = true }, Lua));
    }
}
