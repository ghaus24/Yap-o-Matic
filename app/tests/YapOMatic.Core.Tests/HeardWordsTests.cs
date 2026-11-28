using System.Text.Json;
using YapOMatic.Core;

namespace YapOMatic.Core.Tests;

public class HeardWordsTests
{
    static List<HeardWord> Group(params (string, float)[][] segments) => Transcriber.Words(segments);

    [Fact]
    public void A_word_is_as_sure_as_its_least_likely_piece()
    {
        var words = Group([("[_BEG_]", 0.9f), (" Party", 0.98f), (",", 0.6f), (" are", 0.99f), (" you", 0.99f),
            (" in", 0.97f), (" Mog", 0.41f), ("or", 0.22f), ("?", 0.9f), ("[_TT_150]", 0.1f), ("<|endoftext|>", 0.05f)]);

        Assert.Equal(["Party,", "are", "you", "in", "Mogor?"], words.Select(w => w.Text));
        Assert.Equal(0.98f, words[0].P); // the unsure comma doesn't count against the word
        Assert.Equal(0.22f, words[4].P);
    }

    [Fact]
    public void Each_segment_starts_a_word_and_punctuation_alone_keeps_its_own()
    {
        var words = Group([("Guild", 0.9f), (".", 0.8f)], [("Hi", 0.7f), (" ...", 0.3f)]);

        Assert.Equal(["Guild.", "Hi", "..."], words.Select(w => w.Text));
        Assert.Equal(0.3f, words[2].P);
    }

    [Fact]
    public void Probabilities_are_kept_to_three_places() =>
        Assert.Equal(0.123f, Group([(" hello", 0.123456f)])[0].P);

    [Fact]
    public void Recordings_keep_the_words_and_older_ones_have_none()
    {
        var rec = new DebugRecord { Words = [new("Mogor?", 0.22f)] };
        var back = JsonSerializer.Deserialize<DebugRecord>(JsonSerializer.Serialize(rec))!;
        Assert.Equal(new HeardWord("Mogor?", 0.22f), Assert.Single(back.Words!));

        Assert.Null(JsonSerializer.Deserialize<DebugRecord>("""{"Heard":"hi"}""")!.Words);
    }
}
