using System.Collections.Generic;
using Armaria.Server.DataAccess;
using Xunit;

namespace Armaria.UnitTests.DataAccess;

public sealed class ComicReadingOrderTests
{
    // Volumes in order, a volume's chapters after it, chapters with no volume after every
    // volume, then Specials; decimals between their neighbours.
    [Fact]
    public void ReadingOrder()
    {
        List<(double? Volume, double? Chapter, long Id)> books = new List<(double?, double?, long)>
        {
            (null, null, 1), (null, 40, 2), (2, null, 3), (1, 2, 4), (1, 1, 5), (null, 39.5, 6), (10.5, null, 7), (10, null, 8),
        };

        books.Sort((a, b) => ComicRepository.CompareReadingOrder(a.Volume, a.Chapter, a.Id, b.Volume, b.Chapter, b.Id));

        Assert.Equal(new long[] { 5, 4, 3, 8, 7, 6, 2, 1 }, books.ConvertAll(b => b.Id));
    }
}
