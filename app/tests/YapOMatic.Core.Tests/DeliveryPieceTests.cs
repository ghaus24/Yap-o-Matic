using YapOMatic.Core;

namespace YapOMatic.Core.Tests;

public class ChatLinesTests
{
    [Fact]
    public void Short_text_is_one_final_line() =>
        Assert.Equal(["/yap guild anyone up for keys"], ChatLines.Build("guild anyone up for keys"));

    [Fact]
    public void Long_text_splits_at_words_with_append_prefix()
    {
        var text = string.Join(" ", Enumerable.Repeat("abcdefghi", 60)); // 599 chars
        var lines = ChatLines.Build(text);
        Assert.Equal(3, lines.Count);
        Assert.StartsWith("/yap+ ", lines[0]);
        Assert.StartsWith("/yap+ ", lines[1]);
        Assert.StartsWith("/yap ", lines[2]);
        Assert.All(lines, l => Assert.True(l.Length <= 255, $"{l.Length} chars"));
        var rejoined = string.Join(" ", lines.Select(l => l[(l.IndexOf(' ') + 1)..]));
        Assert.Equal(text, rejoined);
    }

    [Fact]
    public void Exactly_max_fits_in_one_line() =>
        Assert.Single(ChatLines.Build(new string('a', 240)));

    [Fact]
    public void Giant_word_is_hard_split()
    {
        var lines = ChatLines.Build(new string('x', 500), max: 240);
        Assert.Equal(["/yap+ " + new string('x', 240), "/yap+ " + new string('x', 240), "/yap " + new string('x', 20)], lines);
    }

    [Fact]
    public void Collapses_extra_spaces() =>
        Assert.Equal(["/yap a b"], ChatLines.Build("  a   b  "));

    [Fact]
    public void Empty_text_gives_no_lines() => Assert.Empty(ChatLines.Build("   "));

    [Theory]
    [InlineData("Slash dance.", "/dance")]
    [InlineData("slash, Dance!", "/dance")]
    [InlineData("Slash roll 100", "/roll 100")]
    [InlineData("/Dance.", "/dance")]
    [InlineData("/lol", "/lol")]
    public void Slash_commands_are_typed_directly(string heard, string typed) =>
        Assert.Equal([typed], ChatLines.Build(heard));

    [Theory]
    [InlineData("Slash")]
    [InlineData("Guild, slash dance")]
    [InlineData("Slashing prices in trade")]
    public void Other_text_goes_to_the_addon(string heard) =>
        Assert.StartsWith("/yap ", ChatLines.Build(heard).Single());
}

public class WowInstallTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "yapomatic-install-" + Guid.NewGuid(), "World of Warcraft");

    // Shapes copied from a real WoW: Forever install (keys/hosts trimmed).
    const string BuildInfo =
        "Branch!STRING:0|Active!DEC:1|Build Key!HEX:16|Tags!STRING:0|Version!STRING:0|Product!STRING:0\n" +
        "us|1|9006ba69|Windows x86_64 US? enUS speech?|11.2.5.60000|wow\n" +
        "us|1|0e139f0e|Windows x86_64 US? enUS speech?|1.60.1.70790|wowf\n";

    public WowInstallTests()
    {
        MakeFlavor("_retail_", "wow", "Wow.exe");
        MakeFlavor("_forever_", "wowf", "BlizzardError.exe", "Wow.exe");
        File.WriteAllText(Path.Combine(_root, ".build.info"), BuildInfo);
    }

    void MakeFlavor(string folder, string product, params string[] exes)
    {
        var dir = Directory.CreateDirectory(Path.Combine(_root, folder)).FullName;
        File.WriteAllText(Path.Combine(dir, ".flavor.info"), "Product Flavor!STRING:0\n" + product + "\n");
        foreach (var exe in exes) File.WriteAllText(Path.Combine(dir, exe), "");
    }

    [Fact]
    public void Finds_forever_from_root_skipping_retail_and_helper_exe()
    {
        var w = WowInstall.Detect([null, @"Z:\nope", _root], "wowf");
        Assert.NotNull(w);
        Assert.Equal(Path.Combine(_root, "_forever_"), w.FlavorDirectory);
        Assert.Equal("Wow.exe", Path.GetFileName(w.ExePath));
        Assert.Equal("1.60.1.70790", w.Version);
    }

    [Fact]
    public void Accepts_flavor_folder_as_candidate()
    {
        // The registry's InstallPath points at the last-launched flavor, possibly retail.
        var w = WowInstall.Detect([Path.Combine(_root, "_retail_") + Path.DirectorySeparatorChar], "wowf");
        Assert.Equal(Path.Combine(_root, "_forever_"), w?.FlavorDirectory);
    }

    [Fact]
    public void Returns_null_when_product_not_installed() =>
        Assert.Null(WowInstall.Detect([_root], "wowx"));

    [Fact]
    public void Parses_real_build_info_header_types() =>
        Assert.Equal("11.2.5.60000", WowInstall.ReadBuildVersion(BuildInfo, "wow"));

    public void Dispose() => Directory.Delete(Path.GetDirectoryName(_root)!, recursive: true);
}
