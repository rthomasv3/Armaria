using System.Collections.Generic;
using System.Linq;
using Microsoft.Data.Sqlite;
using Armaria.Server.DataAccess;
using Armaria.Server.DataAccess.Data;
using Xunit;

namespace Armaria.UnitTests.DataAccess;

// What an upload is compared with. Two libraries: Books (1) with Dune in a folder of its own
// (two editions, three files), a second Dune by someone else, a private edition, a missing
// file and one nothing uses; Comics (2) with One Piece and a Special.
public sealed class UploadRepositoryTests : System.IDisposable
{
    private readonly InMemoryDatabase _db = new InMemoryDatabase();
    private readonly UploadRepository _repository;

    public UploadRepositoryTests()
    {
        _repository = new UploadRepository(_db.ConnectionManager);
        Sql(@"
            INSERT INTO app_user (id, username, password_hash, role, created_at) VALUES (1, 'ada', 'x', 'user', 0);
            INSERT INTO library (id, name, root_path, type, created_at) VALUES (1, 'Books', '/b', 'books', 0), (2, 'Comics', '/c', 'comics', 0);

            INSERT INTO book (id, library_id, title, sort_title, created_at, updated_at) VALUES
                (1, 1, 'Dune', 'Dune', 0, 0), (2, 1, 'DUNE', 'DUNE', 0, 0), (3, 1, 'Dune Messiah', 'Dune Messiah', 0, 0);
            INSERT INTO edition (id, book_id, name, private_to_user_id, created_at, updated_at) VALUES
                (1, 1, 'Standard', NULL, 0, 0), (2, 1, 'Illustrated', NULL, 0, 0), (3, 2, 'Standard', NULL, 0, 0),
                (4, 3, 'Standard', NULL, 0, 0), (5, 1, 'Mine', 1, 0, 0);
            INSERT INTO stored_file (id, library_id, relative_path, sha256, koreader_md5, size_bytes, modified_at, missing_since, created_at) VALUES
                (1, 1, 'Frank Herbert/Dune/Dune.epub', 'aaa', 'm', 1, 0, NULL, 0),
                (2, 1, 'Frank Herbert/Dune/Dune.mobi', 'bbb', 'm', 1, 0, NULL, 0),
                (3, 1, 'Frank Herbert/Dune/Dune - Illustrated.epub', 'ccc', 'm', 1, 0, NULL, 0),
                (4, 1, 'Other/Dune.epub', 'ddd', 'm', 1, 0, 500, 0),
                (5, 1, 'Frank Herbert/Dune Messiah/Dune Messiah.epub', 'eee', 'm', 1, 0, NULL, 0),
                (6, 1, 'Frank Herbert/Dune/Extras/Map.pdf', 'fff', 'm', 1, 0, NULL, 0),
                (7, 1, 'Frank Herbert/Dune/Dune - Mine.epub', 'ggg', 'm', 1, 0, NULL, 0),
                (8, 2, 'One Piece/One Piece v03.cbz', 'aaa', 'm', 1, 0, NULL, 0),
                (9, 2, 'One Piece/Extra.cbz', 'hhh', 'm', 1, 0, NULL, 0);
            INSERT INTO file (id, edition_id, stored_file_id, format, created_at) VALUES
                (1, 1, 1, 'epub', 0), (2, 1, 2, 'mobi', 0), (3, 2, 3, 'epub', 0), (4, 3, 4, 'epub', 0), (5, 4, 5, 'epub', 0), (6, 5, 7, 'epub', 0);

            INSERT INTO person (id, name, sort_name, created_at) VALUES (1, 'Frank Herbert', 'Herbert, Frank', 0), (2, 'Brian Herbert', 'Herbert, Brian', 0), (3, 'John Schoenherr', 'Schoenherr, John', 0);
            INSERT INTO book_contributor (book_id, person_id, role, ordinal) VALUES (1, 2, 'aut', 1), (1, 1, 'aut', 0), (1, 3, 'ill', 2), (3, 1, 'aut', 0);

            INSERT INTO series (id, library_id, name, sort_name, created_at) VALUES (1, 2, 'One Piece', 'One Piece', 0), (2, 1, 'One Piece', 'One Piece', 0);
            INSERT INTO series_edition (id, series_id, name, created_at) VALUES (1, 1, 'Standard', 0), (2, 1, 'Deluxe', 0);
            INSERT INTO book (id, library_id, title, sort_title, series_edition_id, volume_number, volume_kind, chapter_number, created_at, updated_at) VALUES
                (10, 2, 'One Piece v03', 'One Piece v03', 1, 3, 'volume', NULL, 0, 0),
                (11, 2, 'Extra', 'Extra', 1, NULL, NULL, NULL, 0, 0),
                (12, 2, 'One Piece v03 deluxe', 'x', 2, 3, 'volume', NULL, 0, 0),
                (13, 2, 'One Piece ch3', 'x', 1, NULL, NULL, 3, 0, 0),
                (14, 2, 'One Piece v03 ch3', 'x', 1, 3, 'volume', 3, 0, 0);
            INSERT INTO edition (id, book_id, name, created_at, updated_at) VALUES (10, 10, 'Standard', 0, 0), (11, 11, 'Standard', 0, 0);
            INSERT INTO file (id, edition_id, stored_file_id, format, created_at) VALUES (10, 10, 8, 'cbz', 0), (11, 11, 9, 'cbz', 0);");
    }

    public void Dispose()
    {
        _db.Dispose();
    }

    [Fact]
    public void FindSameFile_IsByContent_InOneLibrary_AndOnlyWhatsStillThere()
    {
        UploadMatchFileData same = Assert.Single(_repository.FindSameFile(1, "aaa"));
        Assert.Equal(1, same.StoredFileId);
        Assert.Equal("Frank Herbert/Dune/Dune.epub", same.RelativePath);
        Assert.Equal((1L, 1L, "Standard", FileFormat.Epub, 1L, "Dune"),
            (same.FileId, same.EditionId, same.EditionName, same.Format, same.BookId, same.BookTitle));
        Assert.Null(same.PrivateToUserId);

        Assert.Equal(10, Assert.Single(_repository.FindSameFile(2, "aaa")).BookId);
        // Missing since yesterday: not there.
        Assert.Empty(_repository.FindSameFile(1, "ddd"));
        Assert.Empty(_repository.FindSameFile(1, "nope"));
    }

    [Fact]
    public void FindSameFile_AFileNothingUses_IsStillThere()
    {
        UploadMatchFileData unused = Assert.Single(_repository.FindSameFile(1, "fff"));

        Assert.Equal("Frank Herbert/Dune/Extras/Map.pdf", unused.RelativePath);
        Assert.Equal(0, unused.FileId);
        Assert.Equal(0, unused.BookId);
        Assert.Null(unused.BookTitle);
    }

    [Fact]
    public void FindBooksByTitle_IgnoresCase_AndBringsAuthorsAndFiles()
    {
        List<UploadMatchBookData> books = _repository.FindBooksByTitle(1, "dune");

        Assert.Equal(new long[] { 1, 2 }, books.Select(book => book.Id));
        UploadMatchBookData dune = books[0];
        Assert.Equal("Dune", dune.Title);
        Assert.Equal(1, dune.LibraryId);
        // Authors only, in their order; the illustrator isn't one.
        Assert.Equal(new[] { "Frank Herbert", "Brian Herbert" }, dune.Authors);
        Assert.Equal(new long[] { 1, 2, 3, 7 }, dune.Files.Select(file => file.StoredFileId));
        Assert.Equal(new[] { "Standard", "Standard", "Illustrated", "Mine" }, dune.Files.Select(file => file.EditionName));
        Assert.Equal(new long?[] { null, null, null, 1 }, dune.Files.Select(file => file.PrivateToUserId));
        Assert.Equal(FileFormat.Mobi, dune.Files[1].Format);

        UploadMatchBookData other = books[1];
        Assert.Empty(other.Authors);
        Assert.Equal(500, Assert.Single(other.Files).MissingSince);

        Assert.Empty(_repository.FindBooksByTitle(2, "dune"));
        Assert.Empty(_repository.FindBooksByTitle(1, "Dun"));
    }

    [Fact]
    public void GetBook_OrNull()
    {
        UploadMatchBookData messiah = _repository.GetBook(3);

        Assert.Equal("Dune Messiah", messiah.Title);
        Assert.Equal(new[] { "Frank Herbert" }, messiah.Authors);
        Assert.Equal("Frank Herbert/Dune Messiah/Dune Messiah.epub", Assert.Single(messiah.Files).RelativePath);
        Assert.Null(_repository.GetBook(999));
    }

    [Fact]
    public void GetFilesInFolder_IsOnlyWhatsDirectlyInIt()
    {
        List<UploadMatchFileData> files = _repository.GetFilesInFolder(1, "Frank Herbert/Dune");

        // Not Dune Messiah's folder beside it, nor Extras below it; the private one too.
        Assert.Equal(new long[] { 1, 2, 3, 7 }, files.Select(file => file.StoredFileId));
        Assert.Equal(new long[] { 1, 1, 1, 1 }, files.Select(file => file.BookId));

        Assert.Equal(6, Assert.Single(_repository.GetFilesInFolder(1, "Frank Herbert/Dune/Extras")).StoredFileId);
        Assert.Empty(_repository.GetFilesInFolder(1, "Frank Herbert"));
        Assert.Empty(_repository.GetFilesInFolder(1, "frank herbert/dune"));
        Assert.Empty(_repository.GetFilesInFolder(2, "Frank Herbert/Dune"));
        Assert.Equal(new long[] { 8, 9 }, _repository.GetFilesInFolder(2, "One Piece").Select(file => file.StoredFileId));
    }

    [Fact]
    public void FindSeriesName_IgnoresCase_InOneLibrary()
    {
        Assert.Equal("One Piece", _repository.FindSeriesName(2, "one piece"));
        Assert.Null(_repository.FindSeriesName(2, "One"));
        Assert.Null(_repository.FindSeriesName(999, "One Piece"));
    }

    [Fact]
    public void FindComics_IsBySeriesEditionAndBothNumbers()
    {
        Assert.Equal(new long[] { 10 }, Ids(_repository.FindComics(2, "ONE PIECE", "standard", 3, null)));
        Assert.Equal(new long[] { 12 }, Ids(_repository.FindComics(2, "One Piece", "Deluxe", 3, null)));
        Assert.Equal(new long[] { 13 }, Ids(_repository.FindComics(2, "One Piece", "Standard", null, 3)));
        Assert.Equal(new long[] { 14 }, Ids(_repository.FindComics(2, "One Piece", "Standard", 3, 3)));
        // No numbers: the Specials.
        Assert.Equal(new long[] { 11 }, Ids(_repository.FindComics(2, "One Piece", "Standard", null, null)));
        Assert.Empty(_repository.FindComics(2, "One Piece", "Standard", 4, null));
        Assert.Empty(_repository.FindComics(1, "One Piece", "Standard", 3, null));

        UploadMatchBookData volume = _repository.FindComics(2, "One Piece", "Standard", 3, null)[0];
        Assert.Equal("One Piece/One Piece v03.cbz", Assert.Single(volume.Files).RelativePath);
    }

    private static IEnumerable<long> Ids(List<UploadMatchBookData> books)
    {
        return books.Select(book => book.Id);
    }

    private void Sql(string sql)
    {
        using SqliteConnection connection = _db.ConnectionManager.CreateConnection();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}
