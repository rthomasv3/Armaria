using Armaria.Server.Services.Search;
using Xunit;

namespace Armaria.UnitTests.Services;

public sealed class SearchTextTests
{
    [Theory]
    [InlineData("Dune: Messiah", "dune messiah")]
    [InlineData("  The — Final   Empire!  ", "the final empire")]
    [InlineData("Philosopher’s Stone", "philosopher s stone")]
    [InlineData("the final empire", "the final empire")]
    [InlineData("Łódź", "lodz")]
    [InlineData("進撃の巨人", "進撃の巨人")]
    [InlineData("!!!", "")]
    public void FoldsAndTurnsPunctuationIntoSingleSpaces(string text, string searchable)
    {
        Assert.Equal(searchable, SearchText.Of(text));
    }

    [Theory]
    [InlineData("Pokémon Adventures", "pokemon", 0, 7)]
    [InlineData("Visiting Łódź today", "lodz", 9, 4)]
    [InlineData("The Æsop Collection", "aesop", 4, 4)]
    [InlineData("Dune: Messiah", "dune messiah", 0, 13)]
    [InlineData("The Philosopher’s Stone", "philosopher s", 4, 13)]
    [InlineData("ＯＮＥ ＰＩＥＣＥ", "piece", 4, 5)]
    public void Find_GivesTheMatchInTheOriginalText(string text, string phrase, int start, int length)
    {
        Assert.Equal((start, length), SearchText.Find(text, phrase));
    }

    [Fact]
    public void Find_IsNullWhenAbsent()
    {
        Assert.Null(SearchText.Find("Dune", "messiah"));
    }
}
