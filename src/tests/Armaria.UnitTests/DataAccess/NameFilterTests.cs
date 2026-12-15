using Armaria.Server.DataAccess;
using Microsoft.Data.Sqlite;
using Xunit;

namespace Armaria.UnitTests.DataAccess;

// The listings' text filter (NameFilter): what the registered function answers, and that
// the SQL it gives agrees with it for plain and for accented names.
public sealed class NameFilterTests
{
    [Theory]
    [InlineData("Charlotte Brontë", "bronte", true)]
    [InlineData("Charlotte Brontë", "brontë", true)]
    [InlineData("CHARLOTTE BRONTË", "bronte", true)]
    [InlineData("Łódź", "lodz", true)]
    [InlineData("Æon Flux", "aeon", true)]
    [InlineData("Ｆｕｌｌ Ｗｉｄｔｈ", "full width", true)]
    [InlineData("Dune: Messiah", "dune messiah", false)]
    [InlineData("Brontë", "brontes", false)]
    [InlineData(null, "bronte", false)]
    public void Has_ComparesFoldedText(string name, string typed, bool expected)
    {
        Assert.Equal(expected, NameFilter.Has(name, NameFilter.Folded(typed)));
    }

    [Fact]
    public void Like_FoldsWhatWasTyped_AndEscapesWildcards()
    {
        Assert.Equal("%bronte%", NameFilter.Like("  BRONTË "));
        Assert.Equal(@"%100\% \_ \\%", NameFilter.Like(@"100% _ \"));
    }

    // Every connection the server opens can run the filter.
    [Theory]
    [InlineData("Jane Eyre", "EYRE", 1)]
    [InlineData("Jane Eyre", "eyré", 1)]
    [InlineData("Pokémon", "pokemon", 1)]
    [InlineData("Pokémon", "POKÉMON", 1)]
    [InlineData("Pokémon", "digimon", 0)]
    [InlineData("東京", "東京", 1)]
    public void Sql_MatchesThroughAConnectionFromTheManager(string name, string typed, long expected)
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        using SqliteConnection connection = db.ConnectionManager.CreateConnection();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = $"SELECT {NameFilter.Sql("@name")}";
        command.Parameters.AddWithValue("@name", name);
        command.Parameters.AddWithValue("@text", NameFilter.Like(typed));
        command.Parameters.AddWithValue("@folded", NameFilter.Folded(typed));

        Assert.Equal(expected, (long)command.ExecuteScalar());
    }
}
