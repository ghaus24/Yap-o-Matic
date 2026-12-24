using YapOMatic.Core;

namespace YapOMatic.Core.Tests;

public class SpeechLanguagesTests
{
    [Fact]
    public void Offered_languages_have_one_code_each_and_start_with_English()
    {
        Assert.Equal("en", SpeechLanguages.All[0].Code);
        Assert.Equal(SpeechLanguages.All.Length, SpeechLanguages.All.Select(l => l.Code).Distinct().Count());
        Assert.Equal(new DictationSettings().Language, SpeechLanguages.All[0].Code); // the default is offered
    }

    [Fact]
    public void A_code_typed_into_the_settings_file_shows_as_it_is()
    {
        Assert.Equal("German (Deutsch)", SpeechLanguages.Name("DE"));
        Assert.Equal("nl", SpeechLanguages.Name("nl"));
    }
}
