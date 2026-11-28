using YapOMatic.Core;

namespace YapOMatic.Core.Tests;

public class HotkeyBindingTests
{
    [Theory]
    [InlineData(HotkeyBinding.ModControl | HotkeyBinding.ModShift, 0x7B, "Ctrl+Shift+F12")]
    [InlineData(0u, 0x7C, "F13")]
    [InlineData(HotkeyBinding.ModAlt, 0x41, "Alt+A")]
    [InlineData(0u, 0xC0, "`")]
    public void Format_round_trips_through_Parse(uint mods, uint vk, string text)
    {
        Assert.Equal(text, HotkeyBinding.Format(mods, vk));
        var h = HotkeyBinding.Parse(text);
        Assert.Equal((mods, vk), (h.Modifiers, h.VirtualKey));
    }

    [Fact]
    public void Format_rejects_unnameable_keys() => Assert.Null(HotkeyBinding.Format(0, 0x10)); // Shift alone

    [Fact]
    public void Parses_modifiers_and_function_key()
    {
        var h = HotkeyBinding.Parse("Ctrl+Shift+F12");
        Assert.Equal(HotkeyBinding.ModControl | HotkeyBinding.ModShift, h.Modifiers);
        Assert.Equal(0x7Bu, h.VirtualKey);
        Assert.Equal("Ctrl+Shift+F12", h.Display);
    }

    [Theory]
    [InlineData("f13", 0x7Cu)]
    [InlineData("F24", 0x87u)]
    [InlineData("a", (uint)'A')]
    [InlineData("7", (uint)'7')]
    [InlineData("NumPad5", 0x65u)]
    [InlineData("Pause", 0x13u)]
    public void Parses_single_keys(string text, uint vk)
    {
        var h = HotkeyBinding.Parse(text);
        Assert.Equal(0u, h.Modifiers);
        Assert.Equal(vk, h.VirtualKey);
    }

    [Fact]
    public void Is_case_and_space_insensitive_and_normalizes_order()
    {
        var h = HotkeyBinding.Parse(" shift + alt + ctrl + x ");
        Assert.Equal(HotkeyBinding.ModAlt | HotkeyBinding.ModControl | HotkeyBinding.ModShift, h.Modifiers);
        Assert.Equal("Ctrl+Alt+Shift+X", h.Display);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Ctrl+Shift")]
    [InlineData("Hyper+F1")]
    [InlineData("Ctrl+F25")]
    public void Rejects_invalid(string text) =>
        Assert.Throws<FormatException>(() => HotkeyBinding.Parse(text));
}
