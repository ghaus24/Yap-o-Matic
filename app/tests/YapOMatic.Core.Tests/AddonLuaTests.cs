namespace YapOMatic.Core.Tests;

/// <summary>The addon's text logic as the dev tools call it.</summary>
public class AddonLuaTests
{
    readonly AddonLua _lua = AddonLua.FromRepo();

    [Fact]
    public void PickWhisper_picks_among_the_names_given()
    {
        string[] names = ["Gromash Ironhand", "Grim Stone"];
        Assert.Equal(("Gromash Ironhand", (IReadOnlyList<string>?)null), _lua.PickWhisper("Whisper Gromish, hi", names));
        Assert.Null(_lua.PickWhisper("Guild, hi", names));
        var tie = _lua.PickWhisper("Whisper Girthquake, hi", ["Girthquake Tremor", "Girthquake Stone"]);
        Assert.Null(tie!.Value.Name);
        Assert.Equal(2, tie.Value.Ties!.Count);
    }

    [Fact]
    public void Kind_says_whether_the_addon_takes_a_dictation_by_the_saved_settings()
    {
        var lua = AddonLua.FromRepo();
        Assert.Equal("message", lua.Kind("Guild, hi"));
        Assert.Equal("error", lua.Kind("Hello there"));
        Assert.Equal("cancel", lua.Kind("Guild, hi, scratch that"));
        Assert.True(lua.UseSaved("""YapOMaticDB = { default = "GUILD", channelWords = { ["gilde"] = "GUILD" } }"""));
        Assert.Equal("message", lua.Kind("Hello there", saved: true));
        Assert.Equal("message", lua.Kind("Gilde, hallo", saved: true));
    }

    [Fact]
    public void Cleanup_applies_the_default_corrections_and_slang()
    {
        Assert.Equal("Guild, LFM, need DPS, lol", _lua.Cleanup("Guild, L F M, need D P S, LOL."));
    }

    [Fact]
    public void DiffPairs_gives_the_misheard_stretches_and_the_case_changes()
    {
        var (pairs, slang) = _lua.DiffPairs("Guild, my suck you buzz died in brd", "Guild, my succubus died in BRD");
        Assert.Equal([("suck you buzz", "succubus")], pairs);
        Assert.Equal(["BRD"], slang);
        Assert.Empty(_lua.DiffPairs("Guild, same", "Guild, same").Pairs);
    }

    [Fact]
    public void Terms_are_the_default_slang_and_what_corrections_write()
    {
        var terms = _lua.Terms();
        Assert.Contains("LFM", terms);
        Assert.Contains("AoE", terms);
        Assert.Equal(terms.Count, terms.Distinct().Count());
    }
}
