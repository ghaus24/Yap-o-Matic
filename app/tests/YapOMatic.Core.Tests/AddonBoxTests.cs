using YapOMatic.Core;

namespace YapOMatic.Core.Tests;

public class AddonBoxTests
{
    [Fact]
    public void Mode_and_place_are_read_from_the_saved_settings()
    {
        var box = AddonNames.ParseBox("YapOMaticDB = {\n[\"mode\"] = \"confirm\",\n[\"place\"] = {\n[\"y\"] = -0.5951,\n[\"x\"] = 0.0289,\n[\"point\"] = \"TOPLEFT\",\n},\n}\n");
        Assert.True(box.Confirm);
        Assert.Equal(new AddonNames.BoxPlace("TOPLEFT", 0.0289, -0.5951), box.Place);
    }

    [Fact]
    public void The_screen_height_in_ui_units_is_read_too()
    {
        Assert.Equal(960, AddonNames.ParseBox("YapOMaticDB = { uiHeight = 960 }").UiHeight);
        Assert.Null(AddonNames.ParseBox("YapOMaticDB = { uiHeight = 3 }").UiHeight);
        Assert.Null(AddonNames.ParseBox("YapOMaticDB = {}").UiHeight);
    }

    [Fact]
    public void Auto_mode_and_no_place()
    {
        var box = AddonNames.ParseBox("YapOMaticDB = { mode = \"auto\" }");
        Assert.False(box.Confirm);
        Assert.Null(box.Place);
    }

    [Fact]
    public void A_broken_file_or_a_place_that_makes_no_sense_counts_as_none()
    {
        Assert.Equal(new AddonNames.BoxSettings(false, null), AddonNames.ParseBox("YapOMaticDB = {"));
        Assert.Null(AddonNames.ParseBox("YapOMaticDB = { place = { point = \"MIDDLE\", x = 0, y = 0 } }").Place);
        Assert.Null(AddonNames.ParseBox("YapOMaticDB = { place = { point = \"TOP\", x = 0, y = -40 } }").Place);
    }
}
