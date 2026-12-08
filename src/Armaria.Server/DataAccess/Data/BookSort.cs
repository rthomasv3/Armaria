namespace Armaria.Server.DataAccess.Data;

public enum BookSort
{
    Title,
    // The first author's sort name.
    Author,
    // The earliest published year among the visible editions.
    Published,
    // When the book was added.
    Added,
    // Position in the series: the group's series when grouped by series, else the
    // SeriesId scope's; otherwise by title.
    Series,
    // When this user last read it (any edition); never read comes last either way.
    LastRead,
}
