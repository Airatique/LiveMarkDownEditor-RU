using Shouldly;
using UI.Spelling;
using UI.Tests.TestDoubles;
using Xunit;

namespace UI.Tests.Spelling;

public sealed class RussianEnglishDictionaryTests
{
    [Fact]
    public void SpellCheck_AndSuggestions_UseTheDictionaryOfTheWord()
    {
        var russian = new StubSpellDictionary("Ёжык") { Suggestions = ["Ёжик"] };
        var english = new StubSpellDictionary("teh") { Suggestions = ["the"] };
        var dictionary = new RussianEnglishDictionary(russian, english);

        dictionary.IsMisspelled("Ёжык").ShouldBeTrue();
        dictionary.Suggest("Ёжык").ShouldBe(["Ёжик"]);
        dictionary.IsMisspelled("teh").ShouldBeTrue();
        dictionary.Suggest("teh").ShouldBe(["the"]);
    }
}
