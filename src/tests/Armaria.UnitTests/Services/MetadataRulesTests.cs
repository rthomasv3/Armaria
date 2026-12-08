using Armaria.Server.Services;
using Xunit;

namespace Armaria.UnitTests.Services;

public sealed class MetadataRulesTests
{
    [Theory]
    [InlineData("The Way of Kings", null, "Way of Kings, The")]
    [InlineData("A Memory of Light", null, "Memory of Light, A")]
    [InlineData("An Echo of Things to Come", null, "Echo of Things to Come, An")]
    [InlineData("Theory of Everything", null, "Theory of Everything")]   // "The" must be a whole word
    [InlineData("The", null, "The")]
    [InlineData("The Black Prism", "Black Prism, The", "Black Prism, The")]
    [InlineData("The Black Prism", "Custom Sort", "Custom Sort")]      // the file wins
    [InlineData("Mistborn", "  ", "Mistborn")]
    public void SortTitle(string title, string fromFile, string expected)
    {
        Assert.Equal(expected, MetadataRules.SortTitle(title, fromFile));
    }

    [Theory]
    [InlineData("Leiber, Fritz", "Fritz Leiber")]
    [InlineData("Fritz Leiber", "Fritz Leiber")]
    [InlineData("Random House, Inc.", "Random House, Inc.")]
    [InlineData("Thomas, Jr.", "Thomas, Jr.")]
    [InlineData("A, B, C", "A, B, C")]
    public void DisplayName(string name, string expected)
    {
        Assert.Equal(expected, MetadataRules.DisplayName(name));
    }

    [Theory]
    [InlineData("Brandon Sanderson", "Brandon Sanderson", null, "Sanderson, Brandon")]
    [InlineData("J. R. R. Tolkien", "J. R. R. Tolkien", null, "Tolkien, J. R. R.")]
    [InlineData("Henry Ford II", "Henry Ford II", null, "Ford, Henry II")]
    [InlineData("Martin Luther King Jr.", "Martin Luther King Jr.", null, "King, Martin Luther Jr.")]
    [InlineData("Homer", "Homer", null, "Homer")]
    [InlineData("尾田栄一郎", "尾田栄一郎", null, "尾田栄一郎")]
    [InlineData("Robin Hobb", "Robin Hobb", "Robin Hobb", "Hobb, Robin")]           // Calibre's non-sort file-as
    [InlineData("Brandon Sanderson", "Brandon Sanderson", "Sanderson, B.", "Sanderson, B.")]
    [InlineData("Fritz Leiber", "Leiber, Fritz", null, "Leiber, Fritz")]          // flipped display name
    [InlineData("Homer", "Homer", "Homer", "Homer")]
    public void AuthorSortName(string display, string original, string fromFile, string expected)
    {
        Assert.Equal(expected, MetadataRules.AuthorSortName(display, original, fromFile));
    }

    [Theory]
    [InlineData("Misc/Some_Book.epub", "Some Book")]
    [InlineData("Dune.pdf", "Dune")]
    [InlineData("Folder/.epub", "Untitled")]
    public void TitleFromFileName(string path, string expected)
    {
        Assert.Equal(expected, MetadataRules.TitleFromFileName(path));
    }
}
