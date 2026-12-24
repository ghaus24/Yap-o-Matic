using YapOMatic.Core;

namespace YapOMatic.Core.Tests;

public class WowConfigTests
{
    [Fact]
    public void Ui_scale_is_read_from_its_set_line()
    {
        Assert.Equal(0.8, WowConfig.ParseUiScale("SET locale \"enUS\"\r\nSET uiScale \"0.79999995231628\"\r\nSET GxMaximize \"1\"\r\n")!.Value, 4);
    }

    [Fact]
    public void Use_ui_scale_off_means_one()
    {
        Assert.Equal(1, WowConfig.ParseUiScale("SET useUiScale \"0\"\nSET uiScale \"0.7\"\n"));
    }

    [Fact]
    public void No_ui_scale_or_nonsense_is_unknown()
    {
        Assert.Null(WowConfig.ParseUiScale("SET locale \"enUS\"\n"));
        Assert.Null(WowConfig.ParseUiScale("SET uiScale \"lots\"\n"));
        Assert.Null(WowConfig.ParseUiScale("SET uiScale \"40\"\n"));
    }

    [Fact]
    public void A_missing_file_is_unknown()
    {
        Assert.Null(WowConfig.UiScale(Path.Combine(Path.GetTempPath(), "yom-no-wow-" + Guid.NewGuid())));
    }
}
