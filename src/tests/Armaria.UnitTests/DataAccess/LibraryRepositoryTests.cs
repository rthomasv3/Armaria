using System.Collections.Generic;
using Armaria.Server.DataAccess;
using Armaria.Server.DataAccess.Data;
using Xunit;

namespace Armaria.UnitTests.DataAccess;

public sealed class LibraryRepositoryTests
{
    [Fact]
    public void GetAll_EmptyDatabase_ReturnsNoLibraries()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        LibraryRepository repository = new LibraryRepository(db.ConnectionManager);

        List<LibraryData> libraries = repository.GetAll();

        Assert.Empty(libraries);
    }

    [Fact]
    public void Add_ThenGet_RoundTripsEveryField()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        LibraryRepository repository = new LibraryRepository(db.ConnectionManager);

        long id = repository.Add(new LibraryData { Name = "Manga", RootPath = "/library/manga", Type = LibraryType.Comics });
        LibraryData library = repository.Get(id);

        Assert.True(id > 0);
        Assert.Equal("Manga", library.Name);
        Assert.Equal("/library/manga", library.RootPath);
        Assert.Equal(LibraryType.Comics, library.Type);
        Assert.True(library.CreatedAt > 0);
    }

    [Fact]
    public void Get_UnknownId_ReturnsNull()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        LibraryRepository repository = new LibraryRepository(db.ConnectionManager);

        Assert.Null(repository.Get(42));
    }

    [Fact]
    public void GetAll_OrdersByNameIgnoringCase()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        LibraryRepository repository = new LibraryRepository(db.ConnectionManager);
        repository.Add(new LibraryData { Name = "manga", RootPath = "/a", Type = LibraryType.Comics });
        repository.Add(new LibraryData { Name = "Books", RootPath = "/b", Type = LibraryType.Books });
        repository.Add(new LibraryData { Name = "Comics", RootPath = "/c", Type = LibraryType.Comics });

        List<LibraryData> libraries = repository.GetAll();

        Assert.Equal(new[] { "Books", "Comics", "manga" }, libraries.ConvertAll(l => l.Name));
    }

    [Fact]
    public void Update_ChangesNameAndRootPath()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        LibraryRepository repository = new LibraryRepository(db.ConnectionManager);
        long id = repository.Add(new LibraryData { Name = "Old", RootPath = "/old", Type = LibraryType.Comics });

        repository.Update(new LibraryData { Id = id, Name = "New", RootPath = "/new", Type = LibraryType.Books });
        LibraryData library = repository.Get(id);

        Assert.Equal("New", library.Name);
        Assert.Equal("/new", library.RootPath);
        Assert.Equal(LibraryType.Comics, library.Type);
    }

    [Fact]
    public void Delete_UnknownId_ReturnsFalse()
    {
        using InMemoryDatabase db = new InMemoryDatabase();

        Assert.False(new LibraryRepository(db.ConnectionManager).Delete(42));
    }

    [Fact]
    public void Delete_RemovesEverythingInTheLibraryOnly()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        LibraryRepository repository = new LibraryRepository(db.ConnectionManager);
        long doomed = repository.Add(new LibraryData { Name = "A", RootPath = "/a", Type = LibraryType.Books });
        long kept = repository.Add(new LibraryData { Name = "B", RootPath = "/b", Type = LibraryType.Books });
        Execute(db, $@"
            INSERT INTO app_user (id, username, password_hash, role, created_at) VALUES (1, 'u', 'h', 'admin', 0);
            INSERT INTO book (id, library_id, title, sort_title, created_at, updated_at) VALUES (1, {doomed}, 't', 't', 0, 0), (2, {kept}, 't', 't', 0, 0);
            INSERT INTO edition (id, book_id, created_at, updated_at) VALUES (1, 1, 0, 0), (2, 2, 0, 0);
            INSERT INTO stored_file (id, library_id, relative_path, sha256, koreader_md5, size_bytes, modified_at, created_at)
                VALUES (1, {doomed}, 'a.epub', 's', 'm', 1, 0, 0), (2, {kept}, 'b.epub', 's', 'm', 1, 0, 0);
            INSERT INTO file (id, edition_id, stored_file_id, format, created_at) VALUES (1, 1, 1, 'epub', 0), (2, 2, 2, 'epub', 0);
            INSERT INTO progress (user_id, edition_id, file_id, resource_index, progression, anchor_kind, read_at)
                VALUES (1, 1, 1, 0, 0.5, 'none', 0), (1, 2, 2, 0, 0.5, 'none', 0);");

        Assert.True(repository.Delete(doomed));

        foreach (string table in new[] { "book", "edition", "file", "stored_file", "progress" })
        {
            Assert.Equal(1L, Count(db, table));
        }
        Assert.NotNull(repository.Get(kept));
    }

    [Fact]
    public void HasFiles_CountsOnlyFilesThatAreThere_InThatLibrary()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        LibraryRepository repository = new LibraryRepository(db.ConnectionManager);
        long empty = repository.Add(new LibraryData { Name = "A", RootPath = "/a", Type = LibraryType.Books });
        long gone = repository.Add(new LibraryData { Name = "B", RootPath = "/b", Type = LibraryType.Books });
        long there = repository.Add(new LibraryData { Name = "C", RootPath = "/c", Type = LibraryType.Books });
        Execute(db, $@"
            INSERT INTO stored_file (id, library_id, relative_path, sha256, koreader_md5, size_bytes, modified_at, missing_since, created_at)
                VALUES (1, {gone}, 'b.epub', 's', 'm', 1, 0, 500, 0), (2, {there}, 'c.epub', 's', 'm', 1, 0, NULL, 0),
                    (3, {there}, 'd.epub', 's', 'm', 1, 0, 500, 0);");

        Assert.False(repository.HasFiles(empty));
        Assert.False(repository.HasFiles(gone));
        Assert.True(repository.HasFiles(there));
    }

    private static void Execute(InMemoryDatabase db, string sql)
    {
        using Microsoft.Data.Sqlite.SqliteConnection connection = db.ConnectionManager.CreateConnection();
        using Microsoft.Data.Sqlite.SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static long Count(InMemoryDatabase db, string table)
    {
        using Microsoft.Data.Sqlite.SqliteConnection connection = db.ConnectionManager.CreateConnection();
        using Microsoft.Data.Sqlite.SqliteCommand command = connection.CreateCommand();
        command.CommandText = $"SELECT COUNT(*) FROM {table}";
        return (long)command.ExecuteScalar();
    }
}
