using Armaria.Server.DataAccess;
using Armaria.Server.DataAccess.Data;

namespace Armaria.UnitTests.DataAccess;

// Books for lookup tests, imported through the real repository: no genres, tags,
// description or edition details unless asked for.
public static class LookupTestBooks
{
    public static ImportedIds Add(InMemoryDatabase db, long libraryId, string path, string isbn, string description = null,
        string publisher = null, int? pageCount = null, string genre = null, string tag = null, bool withCover = false)
    {
        ImportData data = new ImportData
        {
            Format = FileFormat.Epub,
            StoredFile = new StoredFileData { LibraryId = libraryId, RelativePath = path, Sha256 = path, KoreaderMd5 = "m", SizeBytes = 1, ModifiedAt = 1 },
            Book = new BookData { Title = "Way of Kings", SortTitle = "Way of Kings", Description = description },
            Edition = new EditionData
            {
                Name = "Standard",
                Isbn = isbn,
                Publisher = publisher,
                PageCount = pageCount,
                LookupState = isbn == null ? LookupState.NoIsbn : LookupState.Pending,
            },
        };
        if (genre != null)
        {
            data.Genres.Add(genre);
        }
        if (tag != null)
        {
            data.Tags.Add(tag);
        }
        if (withCover)
        {
            data.Cover = new CoverData { PublicId = new string('e', 32), Source = CoverSource.Embedded, Width = 300, Height = 450 };
        }
        return new ImportRepository(db.ConnectionManager).Import(data);
    }

    // Distinct valid ISBN-13s (97807653100nc, with a correct check digit c).
    public static string Isbn(int n)
    {
        string body = "97807653" + (1000 + n).ToString(System.Globalization.CultureInfo.InvariantCulture);
        int sum = 0;
        for (int i = 0; i < 12; i++)
        {
            int d = body[i] - '0';
            sum += i % 2 == 0 ? d : d * 3;
        }
        return body + ((10 - sum % 10) % 10);
    }
}
