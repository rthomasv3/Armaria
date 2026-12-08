using Armaria.Server.Services;
using Xunit;

namespace Armaria.UnitTests.Services;

public sealed class GenreListTests
{
    [Theory]
    [InlineData("Fantasy", "Fantasy")]
    [InlineData("science fiction", "Science Fiction")]
    [InlineData("Sci-Fi", "Science Fiction")]
    [InlineData("SF", "Science Fiction")]
    [InlineData("Action & Adventure", "Adventure")]
    [InlineData(" YA ", "Young Adult")]
    [InlineData("Fiction", null)]
    [InlineData("Dark Fantasy", null)]
    [InlineData("General", null)]
    public void Match_BuiltIn(string subject, string expected)
    {
        Assert.Equal(expected, GenreList.Match(subject, new string[0]));
    }

    [Fact]
    public void Match_ExistingGenre_KeepsItsSpelling()
    {
        Assert.Equal("Cyberpunk", GenreList.Match("cyberpunk", new[] { "Cyberpunk" }));
    }
}
