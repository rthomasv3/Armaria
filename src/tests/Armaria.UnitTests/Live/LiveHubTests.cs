using System;
using System.Collections.Generic;
using System.Text.Json;
using Armaria.Server.DataAccess;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Live;
using Armaria.UnitTests.DataAccess;
using Armaria.UnitTests.Fakes;
using Xunit;

namespace Armaria.UnitTests.Live;

// The books hint: what a batch keeps, and that each user hears only about books they can
// see (against a real database, so the visibility rule is the real one).
public sealed class LiveHubTests : IDisposable
{
    private readonly InMemoryDatabase _db = new InMemoryDatabase();
    private readonly LiveHub _hub;
    private readonly long _library;
    private readonly long _me;
    private readonly long _other;

    public LiveHubTests()
    {
        _hub = new LiveHub(new BookRepository(_db.ConnectionManager), new FakeLogService(), new FakeTimeProvider());
        _library = ImportRepositoryTests.AddLibrary(_db);
        UserRepository users = new UserRepository(_db.ConnectionManager);
        _me = users.Add(new UserData { Username = "me", PasswordHash = "h", Role = UserRole.User });
        _other = users.Add(new UserData { Username = "other", PasswordHash = "h", Role = UserRole.User });
    }

    public void Dispose()
    {
        _hub.Dispose();
        _db.Dispose();
    }

    [Fact]
    public void AddedUpdatedAndRemoved_AreHintedToEveryone()
    {
        long first = AddBook("first.epub");
        long second = AddBook("second.epub");
        long added = AddBook("new.epub");

        _hub.BooksUpdated(first, second);
        _hub.BooksAdded(added);
        _hub.BooksRemoved(999);
        Dictionary<long, string> hints = _hub.TakeBooksHints(new[] { _me, _other });

        Assert.Equal(($"{added}", $"{first},{second}", "999"), Lists(hints[_me]));
        Assert.Equal(($"{added}", $"{first},{second}", "999"), Lists(hints[_other]));
    }

    // Each user hears only of books in the libraries they can see; a removed id goes to everyone.
    [Fact]
    public void BooksInALibraryAUserCantSee_AreLeftOutOfTheirHint()
    {
        long vault = new LibraryRepository(_db.ConnectionManager).Add(new LibraryData { Name = "Vault", RootPath = "/v", Type = LibraryType.Books });
        new UserRepository(_db.ConnectionManager).Update(_other, "other", UserRole.User, false, false, new List<long> { _library });
        long open = AddBook("open.epub");
        long hidden = new ImportRepository(_db.ConnectionManager).Import(ImportRepositoryTests.NewBook(vault, "hidden.epub", "A", "S")).BookId;
        long added = new ImportRepository(_db.ConnectionManager).Import(ImportRepositoryTests.NewBook(vault, "new.epub", "A", "S")).BookId;

        _hub.BooksUpdated(open, hidden);
        _hub.BooksAdded(added);
        _hub.BooksRemoved(999);
        Dictionary<long, string> hints = _hub.TakeBooksHints(new[] { _me, _other });

        Assert.Equal(($"{added}", $"{open},{hidden}", "999"), Lists(hints[_me]));
        Assert.Equal(("", $"{open}", "999"), Lists(hints[_other]));

        // With nothing of theirs in the batch, they hear nothing at all.
        _hub.BooksUpdated(hidden);
        hints = _hub.TakeBooksHints(new[] { _me, _other });
        Assert.True(hints.ContainsKey(_me));
        Assert.False(hints.ContainsKey(_other));
    }

    [Fact]
    public void NothingToSee_NoHint_AndTheBatchIsTakenOnce()
    {
        long book = AddBook("a.epub");

        // A book that's gone again by the time the hint is sent.
        _hub.BooksUpdated(12345);
        Assert.Empty(_hub.TakeBooksHints(new[] { _me, _other }));

        _hub.BooksUpdated(book);
        Assert.Equal(2, _hub.TakeBooksHints(new[] { _me, _other }).Count);
        Assert.Empty(_hub.TakeBooksHints(new[] { _me, _other }));
    }

    [Fact]
    public void MissingBooks_AreStillHinted()
    {
        long book = AddBook("a.epub");
        Execute("UPDATE stored_file SET missing_since = 1");

        _hub.BooksUpdated(book);

        Assert.Equal(("", $"{book}", ""), Lists(_hub.TakeBooksHints(new[] { _me })[_me]));
    }

    [Fact]
    public void ABatch_KeepsEachBookInOneList()
    {
        long a = AddBook("a.epub");
        long b = AddBook("b.epub");
        long c = AddBook("c.epub");

        // Added then updated: still added. Updated then removed: removed. Removed then
        // added (an id used again): added.
        _hub.BooksAdded(a);
        _hub.BooksUpdated(a, b);
        _hub.BooksRemoved(b, c);
        _hub.BooksAdded(c);

        Assert.Equal(($"{a},{c}", "", $"{b}"), Lists(_hub.TakeBooksHints(new[] { _me })[_me]));
    }

    [Fact]
    public void ProgressHints_GoOnlyToTheirUser_EachBookOnce()
    {
        _hub.ProgressChanged(_me, 7);
        _hub.ProgressChanged(_me, 3);
        _hub.ProgressChanged(_me, 7);
        _hub.ProgressChanged(_other, 9);

        Dictionary<long, string> hints = _hub.TakeProgressHints();

        Assert.Equal("{\"type\":\"progress\",\"bookIds\":[3,7],\"devices\":{}}", hints[_me]);
        Assert.Equal("{\"type\":\"progress\",\"bookIds\":[9],\"devices\":{}}", hints[_other]);
        Assert.Empty(_hub.TakeProgressHints());
    }

    [Fact]
    public void ProgressHints_NameTheDevicesBehindPlaceSaves()
    {
        // Book 3: saved from one device, twice. Book 7: from two devices.
        _hub.ProgressChanged(_me, 3, deviceId: 12);
        _hub.ProgressChanged(_me, 3, deviceId: 12);
        _hub.ProgressChanged(_me, 7, deviceId: 15);
        _hub.ProgressChanged(_me, 7, deviceId: 12);

        Assert.Equal("{\"type\":\"progress\",\"bookIds\":[3,7],\"devices\":{\"3\":[12],\"7\":[12,15]}}", _hub.TakeProgressHints()[_me]);
    }

    [Fact]
    public void ProgressHints_NameNoDevicesForABookWithAnotherChangeToo()
    {
        // Book 3's status changed as well as its place, in either order: a reader must ask.
        _hub.ProgressChanged(_me, 3, deviceId: 12);
        _hub.ProgressChanged(_me, 3);
        _hub.ProgressChanged(_me, 5);
        _hub.ProgressChanged(_me, 5, deviceId: 12);
        _hub.ProgressChanged(_me, 7, deviceId: 12);

        Assert.Equal("{\"type\":\"progress\",\"bookIds\":[3,5,7],\"devices\":{\"7\":[12]}}", _hub.TakeProgressHints()[_me]);
    }

    [Fact]
    public void ProgressHints_DevicesStartAgainWithEachBatch()
    {
        _hub.ProgressChanged(_me, 3);
        _hub.TakeProgressHints();
        _hub.ProgressChanged(_me, 3, deviceId: 12);

        Assert.Equal("{\"type\":\"progress\",\"bookIds\":[3],\"devices\":{\"3\":[12]}}", _hub.TakeProgressHints()[_me]);
    }

    [Fact]
    public void ProgressHints_AreSeparateFromTheBooksBatch()
    {
        long book = AddBook("a.epub");
        _hub.ProgressChanged(_me, book);

        Assert.Empty(_hub.TakeBooksHints(new[] { _me }));
        Assert.Single(_hub.TakeProgressHints());
    }

    private long AddBook(string path)
    {
        return new ImportRepository(_db.ConnectionManager).Import(ImportRepositoryTests.NewBook(_library, path, "A", "S")).BookId;
    }

    private void Execute(string sql)
    {
        ImportRepositoryTests.Query(_db, sql);
    }

    // The hint's three lists, each as "1,2,3".
    private static (string Added, string Updated, string Removed) Lists(string hint)
    {
        JsonElement root = JsonDocument.Parse(hint).RootElement;
        Assert.Equal("books", root.GetProperty("type").GetString());
        return (Join(root, "added"), Join(root, "updated"), Join(root, "removed"));
    }

    private static string Join(JsonElement root, string name)
    {
        List<string> ids = new List<string>();
        foreach (JsonElement id in root.GetProperty(name).EnumerateArray())
        {
            ids.Add(id.GetInt64().ToString());
        }
        return string.Join(",", ids);
    }
}
