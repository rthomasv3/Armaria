using System;
using Microsoft.Data.Sqlite;
using Armaria.Server.DataAccess;
using Armaria.Server.DataAccess.Data;
using Xunit;

namespace Armaria.UnitTests.DataAccess;

public sealed class ImportRepositoryTests
{
    [Fact]
    public void Import_NewBook_WritesTheWholeGraph()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        long libraryId = AddLibrary(db);
        ImportRepository repository = new ImportRepository(db.ConnectionManager);

        ImportedIds ids = repository.Import(NewBook(libraryId, "a.epub", "Brandon Sanderson", "The Stormlight Archive"));

        Assert.Equal("Way of Kings", Query(db, $"SELECT title FROM book WHERE id = {ids.BookId}"));
        Assert.Equal("Standard", Query(db, $"SELECT name FROM edition WHERE id = {ids.EditionId}"));
        Assert.Equal("epub", Query(db, $"SELECT format FROM file WHERE id = {ids.FileId}"));
        Assert.Equal("a.epub", Query(db, $"SELECT relative_path FROM stored_file WHERE id = {ids.StoredFileId}"));
        Assert.Equal("2", Query(db, $"SELECT COUNT(*) FROM stored_file_resource WHERE stored_file_id = {ids.StoredFileId}"));
        Assert.Equal("Sanderson, Brandon|aut|0", Query(db, "SELECT p.sort_name || '|' || bc.role || '|' || bc.ordinal FROM book_contributor bc JOIN person p ON p.id = bc.person_id"));
        Assert.Equal("1.5", Query(db, "SELECT position FROM book_series"));
        Assert.Equal("Fantasy", Query(db, "SELECT g.name FROM book_genre bg JOIN genre g ON g.id = bg.genre_id"));
        Assert.Equal("Epic", Query(db, "SELECT t.name FROM book_tag bt JOIN tag t ON t.id = bt.tag_id"));
    }

    [Fact]
    public void Import_Comic_StoresPageSizesSpreadsAndReadingDirection()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        long libraryId = AddLibrary(db);
        ImportData data = NewBook(libraryId, "Berserk/Berserk v01.cbz", "Kentaro Miura", "Golden Age");
        data.Format = FileFormat.Cbz;
        data.Book.ReadingDirection = ReadingDirection.RightToLeft;
        data.Resources.Clear();
        data.Resources.Add(new StoredFileResourceData { ResourceIndex = 0, SizeBytes = 1, EntryName = "p01.jpg", Width = 1131, Height = 1600 });
        data.Resources.Add(new StoredFileResourceData { ResourceIndex = 1, SizeBytes = 1, EntryName = "p02.jpg", Width = 2262, Height = 1600, DoublePage = true });

        ImportedIds ids = new ImportRepository(db.ConnectionManager).Import(data);

        Assert.Equal("rtl", Query(db, $"SELECT reading_direction FROM book WHERE id = {ids.BookId}"));
        Assert.Equal("cbz", Query(db, $"SELECT format FROM file WHERE id = {ids.FileId}"));
        Assert.Equal("p01.jpg|1131|1600|0,p02.jpg|2262|1600|1", Query(db, $@"
            SELECT group_concat(entry_name || '|' || width || '|' || height || '|' || double_page, ',')
            FROM (SELECT * FROM stored_file_resource WHERE stored_file_id = {ids.StoredFileId} ORDER BY resource_index)"));
    }

    [Fact]
    public void Import_Book_HasNoReadingDirection()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        long libraryId = AddLibrary(db);

        ImportedIds ids = new ImportRepository(db.ConnectionManager).Import(NewBook(libraryId, "a.epub", "Brandon Sanderson", "The Stormlight Archive"));

        Assert.Equal("", Query(db, $"SELECT reading_direction FROM book WHERE id = {ids.BookId}"));
        Assert.Equal("0", Query(db, $"SELECT MAX(double_page) FROM stored_file_resource WHERE stored_file_id = {ids.StoredFileId}"));
    }

    [Fact]
    public void Import_WithCover_LinksItToTheEdition()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        long libraryId = AddLibrary(db);
        ImportData data = NewBook(libraryId, "a.epub", "Brandon Sanderson", "S");
        data.Cover = new CoverData { PublicId = new string('c', 32), Source = CoverSource.Embedded, Width = 300, Height = 450 };

        ImportedIds ids = new ImportRepository(db.ConnectionManager).Import(data);

        Assert.Equal(new string('c', 32) + "|embedded|300|450",
            Query(db, $"SELECT c.public_id || '|' || c.source || '|' || c.width || '|' || c.height FROM edition e JOIN cover c ON c.id = e.cover_id WHERE e.id = {ids.EditionId}"));
    }

    [Fact]
    public void Import_SecondBook_ReusesPeopleSeriesGenresAndTagsIgnoringCase()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        long libraryId = AddLibrary(db);
        ImportRepository repository = new ImportRepository(db.ConnectionManager);
        repository.Import(NewBook(libraryId, "a.epub", "Brandon Sanderson", "The Stormlight Archive"));

        ImportData second = NewBook(libraryId, "b.epub", "BRANDON SANDERSON", "the stormlight archive");
        second.Contributors[0].SortName = "Different";
        repository.Import(second);

        Assert.Equal("1", Query(db, "SELECT COUNT(*) FROM person"));
        Assert.Equal("Sanderson, Brandon", Query(db, "SELECT sort_name FROM person"));
        Assert.Equal("1", Query(db, "SELECT COUNT(*) FROM series"));
        Assert.Equal("1", Query(db, "SELECT COUNT(*) FROM genre"));
        Assert.Equal("1", Query(db, "SELECT COUNT(*) FROM tag"));
        Assert.Equal("2", Query(db, "SELECT COUNT(*) FROM book_series"));
    }

    [Fact]
    public void Import_IntoExistingEdition_AddsAFormatOnly()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        long libraryId = AddLibrary(db);
        ImportRepository repository = new ImportRepository(db.ConnectionManager);
        ImportedIds first = repository.Import(NewBook(libraryId, "a.epub", "Brandon Sanderson", "The Stormlight Archive"));

        ImportData format = new ImportData { Format = FileFormat.Pdf, ExistingEditionId = first.EditionId, StoredFile = StoredFile(libraryId, "a.pdf") };
        ImportedIds second = repository.Import(format);

        Assert.Equal(first.BookId, second.BookId);
        Assert.Equal(first.EditionId, second.EditionId);
        Assert.Equal("1", Query(db, "SELECT COUNT(*) FROM book"));
        Assert.Equal("epub,pdf", Query(db, "SELECT group_concat(format, ',') FROM (SELECT format FROM file ORDER BY id)"));
    }

    [Fact]
    public void Import_Failure_LeavesNothingBehind()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        long libraryId = AddLibrary(db);
        ImportRepository repository = new ImportRepository(db.ConnectionManager);
        repository.Import(NewBook(libraryId, "a.epub", "Brandon Sanderson", "The Stormlight Archive"));

        // Same path again: the stored_file insert fails partway through the import.
        Assert.Throws<SqliteException>(() => repository.Import(NewBook(libraryId, "a.epub", "Someone Else", "Other Series")));

        Assert.Equal("1", Query(db, "SELECT COUNT(*) FROM book"));
        Assert.Equal("1", Query(db, "SELECT COUNT(*) FROM person"));
        Assert.Equal("1", Query(db, "SELECT COUNT(*) FROM series"));
    }

    [Fact]
    public void Import_UnknownExistingEdition_Throws()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        long libraryId = AddLibrary(db);
        ImportRepository repository = new ImportRepository(db.ConnectionManager);

        Assert.Throws<InvalidOperationException>(() => repository.Import(
            new ImportData { Format = FileFormat.Pdf, ExistingEditionId = 99, StoredFile = StoredFile(libraryId, "x.pdf") }));
        Assert.Equal("0", Query(db, "SELECT COUNT(*) FROM stored_file"));
    }

    [Fact]
    public void GetGenreNames_ListsStoredGenres()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        long libraryId = AddLibrary(db);
        ImportRepository repository = new ImportRepository(db.ConnectionManager);
        repository.Import(NewBook(libraryId, "a.epub", "Brandon Sanderson", "The Stormlight Archive"));

        Assert.Equal(new[] { "Fantasy" }, repository.GetGenreNames());
    }

    public static ImportData NewBook(long libraryId, string path, string author, string series, string title = "Way of Kings")
    {
        ImportData data = new ImportData
        {
            Format = FileFormat.Epub,
            StoredFile = StoredFile(libraryId, path),
            Book = new BookData { Title = title, SortTitle = title },
            Edition = new EditionData { Name = "Standard" },
        };
        data.Resources.Add(new StoredFileResourceData { ResourceIndex = 0, SizeBytes = 100 });
        data.Resources.Add(new StoredFileResourceData { ResourceIndex = 1, SizeBytes = 200 });
        data.Contributors.Add(new ContributorData { Name = author, SortName = "Sanderson, Brandon", Role = "aut" });
        data.Series.Add(new SeriesEntryData { Name = series, SortName = series, Position = 1.5 });
        data.Genres.Add("Fantasy");
        data.Tags.Add("Epic");
        return data;
    }

    private static StoredFileData StoredFile(long libraryId, string path)
    {
        return new StoredFileData { LibraryId = libraryId, RelativePath = path, Sha256 = "s", KoreaderMd5 = "m", SizeBytes = 1, ModifiedAt = 1 };
    }

    [Fact]
    public void Import_RecordsWhoUploadedTheFile_AndNobodyForAScannedOne()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        long libraryId = AddLibrary(db);
        using (SqliteConnection connection = db.ConnectionManager.CreateConnection())
        using (SqliteCommand insert = connection.CreateCommand())
        {
            insert.CommandText = "INSERT INTO app_user (id, username, password_hash, role, created_at) VALUES (7, 'ada', 'x', 'user', 0)";
            insert.ExecuteNonQuery();
        }
        ImportRepository repository = new ImportRepository(db.ConnectionManager);
        ImportData uploaded = NewBook(libraryId, "a.epub", "Brandon Sanderson", "The Stormlight Archive");
        uploaded.StoredFile.UploadedByUserId = 7;

        repository.Import(uploaded);
        repository.Import(NewBook(libraryId, "b.epub", "Brandon Sanderson", "The Stormlight Archive"));

        Assert.Equal("7", Query(db, "SELECT uploaded_by_user_id FROM stored_file WHERE relative_path = 'a.epub'"));
        Assert.Equal("", Query(db, "SELECT uploaded_by_user_id FROM stored_file WHERE relative_path = 'b.epub'"));
    }

    // A user to ask as, who sees every library. The first one in a database has id 1.
    public static long AddUser(InMemoryDatabase db, string username = "someone")
    {
        return new UserRepository(db.ConnectionManager).Add(new UserData { Username = username, PasswordHash = "h", Role = UserRole.User });
    }

    public static long AddLibrary(InMemoryDatabase db)
    {
        return new LibraryRepository(db.ConnectionManager).Add(new LibraryData { Name = "Books", RootPath = "/b", Type = LibraryType.Books });
    }

    public static string Query(InMemoryDatabase db, string sql)
    {
        using SqliteConnection connection = db.ConnectionManager.CreateConnection();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToString(command.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture);
    }
}
