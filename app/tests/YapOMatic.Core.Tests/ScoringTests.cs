namespace YapOMatic.Core.Tests;

public class ScoringTests
{
    static readonly string[] Terms = ["Thrall", "LFM", "Molten Core", "Kael'thas", "Onyxia", "LFM"];

    static (int Found, int Wanted) Score(string truth, string text)
    {
        var r = Scoring.TermRecall(truth, text, Terms);
        return (r.Found, r.Wanted);
    }

    [Fact]
    public void TermRecall_counts_the_terms_said_that_the_text_spells_right()
    {
        var (found, wanted, missed) = Scoring.TermRecall("Guild, LFM Molten Core, ask thrall", "Guild, lfm Molten Core, ask Thrall.", Terms);
        Assert.Equal((2, 3), (found, wanted)); // Onyxia and Kael'thas weren't said; LFM is listed twice but counts once
        Assert.Equal(["LFM"], missed);         // "lfm" isn't how it's written
    }

    [Fact]
    public void TermRecall_takes_whole_words_only()
    {
        Assert.Equal((0, 0), Score("the elfman left", "the elfman left"));
        Assert.Equal((0, 1), Score("ask Thrall", "ask Thralls"));
        Assert.Equal((1, 1), Score("Kael'thas dropped it", "Kael'thas dropped it"));
    }

    [Fact]
    public void TermRecall_with_nothing_said_is_zero_of_zero()
    {
        Assert.Equal((0, 0), Score("Guild, hi", "Guild, hi"));
    }
}
