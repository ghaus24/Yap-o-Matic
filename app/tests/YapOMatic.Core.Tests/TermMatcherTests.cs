namespace YapOMatic.Core.Tests;

/// <summary>Misheard game terms found by sound.</summary>
public class TermMatcherTests
{
    static readonly TermMatcher Matcher = new(
        new[] { "Camp Taurajo", "Loch Modan", "Mulgore", "Durotar", "Darkshore", "Darkshire", "Thrall's Rest" }
            .Select(t => new TermMatcher.Term(t, "place")),
        ["say", "no", "camp", "luck", "in", "and", "the", "middle", "of", "a", "journey", "meet", "me", "at", "dark", "share"]);

    [Theory]
    [InlineData("Say no, Camp Tarajo.", "Say no, Camp Taurajo.")]
    [InlineData("and luck Modan", "and Loch Modan")]
    [InlineData("meet me in durotar", "meet me in Durotar")] // only the capital
    [InlineData("in (Camp Taraho)!", "in (Camp Taurajo)!")]
    public void A_misheard_place_is_proposed(string heard, string fixedText)
    {
        var proposals = Matcher.Match(heard);
        Assert.Single(proposals);
        Assert.Equal("place", proposals[0].Kind);
        Assert.Equal(fixedText, TermMatcher.Apply(heard, proposals));
    }

    [Fact]
    public void The_channel_word_is_not_a_term()
    {
        var matcher = new TermMatcher([new("Whisper", "item"), new("Durotar", "place")], ["in"]);
        var heard = "Wisper Shadow, in Dura Tar";
        Assert.Equal(2, AddonLua.FromRepo().PrefixWords(heard)); // the misheard channel word and the name
        Assert.Equal(0, AddonLua.FromRepo().PrefixWords("Dura Tar"));       // no channel word: not sent, all of it is looked at
        Assert.Equal("Wisper Shadow, in Durotar", TermMatcher.Apply(heard, matcher.Match(heard, skip: 2)));
    }

    [Theory]
    [InlineData("in the middle of a journey")] // ordinary words, whatever they sound like
    [InlineData("in Mogor")]                   // Mulgore is 2.25 away, over the limit for 5 letters
    [InlineData("meet me at Darkshare")]       // Darkshore and Darkshire are equally close
    [InlineData("in Loch Modan")]              // already right, and "Loch" alone isn't looked at again
    [InlineData("at Thrall's Rest")]
    public void Nothing_is_proposed(string heard) => Assert.Empty(Matcher.Match(heard));

    [Fact]
    public void A_name_the_engine_was_given_is_left_alone()
    {
        Assert.Single(Matcher.Match("say Durotan"));
        Assert.Empty(Matcher.Match("say Durotan", ["Durotan Frostwolf"]));
    }

    [Fact]
    public void Two_proposals_in_one_text_are_both_written_in()
    {
        var heard = "Camp Tarajo, and luck Modan.";
        Assert.Equal("Camp Taurajo, and Loch Modan.", TermMatcher.Apply(heard, Matcher.Match(heard)));
    }

    // Zones and a spell nearer to "Mogor" than Mulgore is, as in the game's own list.
    static readonly TermMatcher WithZones = new(
        [new("Mulgore", "zone"), new("Durotar", "zone"), new("The Barrens", "zone"), new("Vigor", "spell"),
         new("Rog'mar", "place"), new("Camp Taurajo", "place"), new("Nine", "zone")],
        ["in", "i'm", "are", "you", "say", "no", "camp", "enchanted", "sword", "nine"]); // "Nine" would tie with Mulgore

    [Theory]
    [InlineData("are you in Mogor?", "are you in Mulgore?")] // a zone after "in", though the spell Vigor is nearer
    [InlineData("I'm Endurotar.", "I'm in Durotar.")]        // "in" run into the zone's name
    [InlineData("Say no, Camp Tarajo.", "Say no, Camp Taurajo.")] // no place word: as before
    public void After_a_place_word_zones_come_first(string heard, string fixedText) =>
        Assert.Equal(fixedText, TermMatcher.Apply(heard, WithZones.Match(heard, places: new(Extra: 1.5))));

    [Theory]
    [InlineData("are you Mogor?")]     // no place word before it
    [InlineData("an Enchanted Sword")] // an ordinary word that starts like "en"
    public void Without_a_place_word_zones_are_not_preferred(string heard) =>
        Assert.DoesNotContain(WithZones.Match(heard, places: new(Extra: 1.5)), p => p.Kind == "zone");

    [Fact]
    public void Narrowing_is_off_unless_asked() =>
        Assert.Empty(WithZones.Match("are you in Mogor?")); // Mulgore is over the usual limit

    [Fact]
    public void An_unsure_word_may_be_further_from_its_term()
    {
        var unsure = new TermMatcher.Confidence([0.97f, 0.30f], Under: 0.6f, Extra: 1.5);
        Assert.Equal("in Mulgore", TermMatcher.Apply("in Mogor", Matcher.Match("in Mogor", confidence: unsure)));
        Assert.Empty(Matcher.Match("in Mogor", confidence: unsure with { P = [0.97f, 0.90f] })); // sure of it: left alone
    }

    [Fact]
    public void A_stretch_takes_its_least_sure_word()
    {
        // "luck" was sure (0.99) and "Modan" not, so "luck Modan" is still looked at.
        var p = Matcher.Match("and luck Modan", confidence: new([0.58f, 0.99f, 0.50f], Under: 0.6f));
        Assert.Equal("Loch Modan", Assert.Single(p).Written);
    }

    [Fact]
    public void Confidence_that_does_not_fit_the_words_is_ignored() =>
        Assert.Single(Matcher.Match("Say no, Camp Tarajo.", confidence: new([0.99f], Under: 0.1f)));

    [Theory]
    [InlineData("pardi", "party")]
    [InlineData("cardi", "party")]
    [InlineData("cardi", "raid")]
    [InlineData("termor", "tremor")]
    [InlineData("camptarajo", "camptaurajo")]
    [InlineData("luckmodan", "lochmodan")]
    [InlineData("mogor", "mulgore")]
    [InlineData("", "abc")]
    public void Sound_distance_is_the_addons(string a, string b) =>
        Assert.Equal(AddonLua.FromRepo().SoundDistance(a, b), TermMatcher.SoundDistance(a, b));
    [Theory]
    [InlineData("taurajo", "toraho")]   // au as o, j between vowels as h
    [InlineData("phalanx", "falanx")]
    [InlineData("mulgore", "mulgor")]   // silent e
    [InlineData("hillsbrad", "hilsbrad")]
    [InlineData("moonbrook", "moonbrook")] // "oo" is a sound of its own
    [InlineData("cinder", "sinder")]
    [InlineData("jaina", "jaina")]      // a j that starts a word is a j
    public void Spoken_spells_a_word_as_it_sounds(string word, string spoken) =>
        Assert.Equal(spoken, TermMatcher.Spoken(word));

    [Fact]
    public void Comparing_by_sound_reaches_a_respelling()
    {
        var terms = new[] { "Taurajo", "Mulgore" }.Select(t => new TermMatcher.Term(t, "place")).ToList();
        Assert.Empty(new TermMatcher(terms, []).Match("Toraho"));   // 2.25 letter edits
        Assert.Equal("Taurajo", Assert.Single(new TermMatcher(terms, [], spoken: true).Match("Toraho")).Written);
    }
    [Fact]
    public void A_term_no_nearer_than_the_English_reading_is_left_alone()
    {
        var matcher = new TermMatcher([new("Duskwood", "zone"), new("Camp Taurajo", "place")], ["tank", "wood", "camp", "void"]);
        Assert.Equal("Duskwood", Assert.Single(matcher.Match("void tank woot")).Written); // 1.75 from Duskwood
        Assert.Empty(matcher.Match("void tank woot", english: new(Margin: 1)));          // 0.25 from "tank wood"
        Assert.Equal("Camp Taurajo", Assert.Single(matcher.Match("Camp Tarajo", english: new(Margin: 1))).Written);
    }

    [Fact]
    public void A_weak_place_word_counts_only_when_asked()
    {
        var matcher = new TermMatcher([new("Desolace", "zone"), new("Mulgore", "zone")], ["me", "and", "steve", "are", "doing"]);
        const string heard = "me and Steve are doing desolous";
        Assert.Empty(matcher.Match(heard, places: new(Extra: 0)));           // 1.25 away, over the limit of 1
        Assert.Equal("Desolace", Assert.Single(matcher.Match(heard, places: new(Extra: 0.5, Weak: true))).Written);
        Assert.Empty(matcher.Match(heard, places: new(Extra: 0.5)));         // "doing" is no place word on its own
    }

    static readonly Lazy<TermMatcher> Shipped = new(() => TermMatcher.LoadForChat(TermMatcher.ShippedFolder));

    [Theory]
    [InlineData("Party, are you in Mogor?", "Party, are you in Mulgore?")]
    [InlineData("Say, I'm Endurotar.", "Say, I'm in Durotar.")]
    [InlineData("Guild, good luck and luck Modan.", "Guild, good luck and Loch Modan.")]
    [InlineData("Say, that's a beautiful raptor.", "Say, that's a beautiful raptor.")] // not the spell Rupture
    [InlineData("Party, void tank, woot woot.", "Party, void tank, woot woot.")]      // not Duskwood
    [InlineData("Guild, welcome Dread Durst.", "Guild, welcome Dread Durst.")]        // a name, not Dream Dust
    public void The_shipped_lists_fix_chat_as_measured(string heard, string sent) =>
        Assert.Equal(sent, Shipped.Value.Correct(heard, [], skip: 1));

}
