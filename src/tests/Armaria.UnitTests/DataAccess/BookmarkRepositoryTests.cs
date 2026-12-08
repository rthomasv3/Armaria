using System;
using System.Collections.Generic;
using Microsoft.Data.Sqlite;
using Armaria.Server.DataAccess;
using Armaria.Server.DataAccess.Data;
using Xunit;

namespace Armaria.UnitTests.DataAccess;

public sealed class BookmarkRepositoryTests : IDisposable
{
    private readonly InMemoryDatabase _db = new InMemoryDatabase();
    private readonly BookmarkRepository _bookmarks;
    private readonly long _alice;
    private readonly long _bob;
    private readonly ImportedIds _book;
    private readonly ImportedIds _other;

    public BookmarkRepositoryTests()
    {
        _bookmarks = new BookmarkRepository(_db.ConnectionManager);
        long library = ImportRepositoryTests.AddLibrary(_db);
        UserRepository users = new UserRepository(_db.ConnectionManager);
        _alice = users.Add(new UserData { Username = "alice", PasswordHash = "h", Role = UserRole.User });
        _bob = users.Add(new UserData { Username = "bob", PasswordHash = "h", Role = UserRole.User });
        ImportRepository import = new ImportRepository(_db.ConnectionManager);
        _book = import.Import(ImportRepositoryTests.NewBook(library, "a.epub", "A", "S"));
        _other = import.Import(ImportRepositoryTests.NewBook(library, "b.epub", "B", "S"));
    }

    public void Dispose()
    {
        _db.Dispose();
    }

    [Fact]
    public void Added_AreListedInBookOrder_WithEveryField()
    {
        long later = _bookmarks.Add(_alice, Bookmark(_book.FileId, 1, 0.5, "epubcfi(/6/4!/4/2/1:0)", "It is a truth", 0.75, 100)).Stored.Id;
        long first = _bookmarks.Add(_alice, Bookmark(_book.FileId, 0, 0.9, null, null, null, 200)).Stored.Id;
        long middle = _bookmarks.Add(_alice, Bookmark(_book.FileId, 1, 0.25, null, "Bingley", 0.6, 300)).Stored.Id;

        List<BookmarkData> listed = _bookmarks.List(_book.FileId, _alice);

        Assert.Equal(new[] { first, middle, later }, listed.ConvertAll(b => b.Id));
        BookmarkData last = listed[2];
        Assert.Equal((_book.FileId, 1, 0.5, (double?)0.75), (last.FileId, last.ResourceIndex, last.Progression, last.TotalProgression));
        Assert.Equal((AnchorKind.Cfi, "epubcfi(/6/4!/4/2/1:0)", "It is a truth", 100L), (last.AnchorKind, last.Anchor, last.Snippet, last.CreatedAt));
        Assert.Equal((AnchorKind.None, (string)null, (string)null, (double?)null), (listed[0].AnchorKind, listed[0].Anchor, listed[0].Snippet, listed[0].TotalProgression));
    }

    [Fact]
    public void List_HasOnlyTheUsersOwn_InThatFile()
    {
        long mine = _bookmarks.Add(_alice, Bookmark(_book.FileId, 0)).Stored.Id;
        _bookmarks.Add(_bob, Bookmark(_book.FileId, 0));
        _bookmarks.Add(_alice, Bookmark(_other.FileId, 0));

        Assert.Equal(mine, Assert.Single(_bookmarks.List(_book.FileId, _alice)).Id);
    }

    [Fact]
    public void Remove_TakesOnlyTheUsersOwn_InThatFile()
    {
        long mine = _bookmarks.Add(_alice, Bookmark(_book.FileId, 0)).Stored.Id;
        long bobs = _bookmarks.Add(_bob, Bookmark(_book.FileId, 0)).Stored.Id;

        Assert.False(_bookmarks.Remove(bobs, _book.FileId, _alice));
        Assert.False(_bookmarks.Remove(mine, _other.FileId, _alice));
        Assert.True(_bookmarks.Remove(mine, _book.FileId, _alice));
        Assert.False(_bookmarks.Remove(mine, _book.FileId, _alice));

        Assert.Empty(_bookmarks.List(_book.FileId, _alice));
        Assert.Single(_bookmarks.List(_book.FileId, _bob));
    }

    [Fact]
    public void DeletingTheFile_DeletesItsBookmarks()
    {
        _bookmarks.Add(_alice, Bookmark(_book.FileId, 0));
        _bookmarks.Add(_alice, Bookmark(_other.FileId, 0));

        Execute($"DELETE FROM file WHERE id = {_book.FileId}");

        Assert.Empty(_bookmarks.List(_book.FileId, _alice));
        Assert.Single(_bookmarks.List(_other.FileId, _alice));
    }

    [Fact]
    public void KoReaderAnchors_AreRejectedByTheSchema()
    {
        Assert.Throws<SqliteException>(() => Execute($@"
            INSERT INTO bookmark (user_id, file_id, resource_index, progression, anchor_kind, created_at)
            VALUES ({_alice}, {_book.FileId}, 0, 0, 'koreader_xpointer', 0)"));
    }

    private static BookmarkData Bookmark(long fileId, int index, double progression = 0, string cfi = null, string snippet = null,
        double? total = null, long createdAt = 1)
    {
        return new BookmarkData
        {
            FileId = fileId,
            ResourceIndex = index,
            Progression = progression,
            TotalProgression = total,
            AnchorKind = cfi == null ? AnchorKind.None : AnchorKind.Cfi,
            Anchor = cfi,
            Snippet = snippet,
            CreatedAt = createdAt,
        };
    }

    private void Execute(string sql)
    {
        using SqliteConnection connection = _db.ConnectionManager.CreateConnection();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}
