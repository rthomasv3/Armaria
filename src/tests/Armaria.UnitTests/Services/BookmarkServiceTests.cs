using System;
using System.Collections.Generic;
using Armaria.Server.DataAccess;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services;
using Armaria.Server.Services.Models;
using Armaria.UnitTests.DataAccess;
using Armaria.UnitTests.Fakes;
using Xunit;

namespace Armaria.UnitTests.Services;

// The service over the real repositories on in-memory SQLite: the position checks shared
// with progress, the total progression, per-file lists and visibility together.
public sealed class BookmarkServiceTests : IDisposable
{
    private const string Cfi = "epubcfi(/6/4!/4/2/1:0)";

    private readonly InMemoryDatabase _db = new InMemoryDatabase();
    private readonly FakeTimeProvider _time = new FakeTimeProvider();
    private readonly BookmarkService _service;
    private readonly long _library;
    private readonly UserData _alice;
    private readonly UserData _bob;

    public BookmarkServiceTests()
    {
        _library = ImportRepositoryTests.AddLibrary(_db);
        _service = new BookmarkService(new BookmarkRepository(_db.ConnectionManager), new ProgressRepository(_db.ConnectionManager), _time);
        UserRepository users = new UserRepository(_db.ConnectionManager);
        _alice = new UserData { Username = "alice", PasswordHash = "h", Role = UserRole.User };
        _alice.Id = users.Add(_alice);
        _bob = new UserData { Username = "bob", PasswordHash = "h", Role = UserRole.User };
        _bob.Id = users.Add(_bob);
    }

    public void Dispose()
    {
        _db.Dispose();
    }

    [Fact]
    public void Add_StoresIt_WithTheServersTotal_TheTime_AndTheTrimmedSnippet()
    {
        ImportedIds book = AddEpub("a.epub");

        BookmarkResult result = _service.Add(book.BookId, book.FileId, _alice, Edit(1, 0.5, AnchorKind.Cfi, Cfi, "  It is a truth universally acknowledged \n"));

        Assert.Equal(BookmarkStatus.Success, result.Status);
        BookmarkData stored = Assert.Single(_service.List(book.BookId, book.FileId, _alice));
        Assert.Equal(result.Bookmark.Id, stored.Id);
        Assert.Equal((book.FileId, 1, 0.5), (stored.FileId, stored.ResourceIndex, stored.Progression));
        // Resources of 100 and 200 bytes: 100 + half of 200, out of 300.
        Assert.Equal(200.0 / 300, stored.TotalProgression.Value, 6);
        Assert.Equal((AnchorKind.Cfi, Cfi, "It is a truth universally acknowledged", _time.NowMs),
            (stored.AnchorKind, stored.Anchor, stored.Snippet, stored.CreatedAt));
    }

    [Fact]
    public void Add_OnAPdfPage_IsThePage_WithNoSnippetWhenThereIsNoText()
    {
        ImportedIds pdf = Add("a.pdf", FileFormat.Pdf, 1, 1, 1, 1);

        BookmarkResult result = _service.Add(pdf.BookId, pdf.FileId, _alice, Edit(2, 0, AnchorKind.None, null, "   "));

        Assert.Equal(BookmarkStatus.Success, result.Status);
        // Pages count up to and including this one.
        Assert.Equal(0.75, result.Bookmark.TotalProgression.Value, 6);
        Assert.Null(result.Bookmark.Snippet);
        Assert.Equal(BookmarkStatus.InvalidAnchor, _service.Add(pdf.BookId, pdf.FileId, _alice, Edit(2, 0, AnchorKind.Cfi, Cfi)).Status);
        Assert.Equal(BookmarkStatus.InvalidPosition, _service.Add(pdf.BookId, pdf.FileId, _alice, Edit(2, 0.5)).Status);
    }

    [Fact]
    public void Add_TheSameSpotAgain_ReturnsTheStoredOne_AndMakesNoSecond()
    {
        // A retry whose answer was lost, or another device on the same layout.
        ImportedIds book = AddEpub("a.epub");
        BookmarkResult first = _service.Add(book.BookId, book.FileId, _alice, Edit(1, 0.5, AnchorKind.Cfi, Cfi, "First"));
        _time.Advance(TimeSpan.FromMinutes(5));

        BookmarkResult again = _service.Add(book.BookId, book.FileId, _alice, Edit(1, 0.5, AnchorKind.Cfi, Cfi, "Again"));

        Assert.Equal((true, BookmarkStatus.Success, false), (first.Created, again.Status, again.Created));
        Assert.Equal((first.Bookmark.Id, "First", first.Bookmark.CreatedAt), (again.Bookmark.Id, again.Bookmark.Snippet, again.Bookmark.CreatedAt));
        Assert.Single(_service.List(book.BookId, book.FileId, _alice));
    }

    [Fact]
    public void Add_ASpotIsTheWholePlace_PagesWithoutAnAnchorIncluded()
    {
        ImportedIds book = AddEpub("a.epub");
        ImportedIds pdf = Add("a.pdf", FileFormat.Pdf, 1, 1, 1, 1);
        _service.Add(book.BookId, book.FileId, _alice, Edit(1, 0.5, AnchorKind.Cfi, Cfi));

        // A nearby spot (another layout's page start) is a bookmark of its own.
        Assert.True(_service.Add(book.BookId, book.FileId, _alice, Edit(1, 0.5, AnchorKind.Cfi, "epubcfi(/6/4!/4/2/1:7)")).Created);
        Assert.True(_service.Add(book.BookId, book.FileId, _alice, Edit(1, 0.51, AnchorKind.Cfi, Cfi)).Created);
        // Another user's is theirs.
        Assert.True(_service.Add(book.BookId, book.FileId, _bob, Edit(1, 0.5, AnchorKind.Cfi, Cfi)).Created);
        // A PDF page has no anchor: the page again is the same bookmark.
        Assert.True(_service.Add(pdf.BookId, pdf.FileId, _alice, Edit(2, 0)).Created);
        Assert.False(_service.Add(pdf.BookId, pdf.FileId, _alice, Edit(2, 0)).Created);
        Assert.Single(_service.List(pdf.BookId, pdf.FileId, _alice));
        Assert.Equal(3, _service.List(book.BookId, book.FileId, _alice).Count);
    }

    [Theory]
    [InlineData(2, 0.0, "none", null, BookmarkStatus.InvalidPosition)]
    [InlineData(0, 1.5, "none", null, BookmarkStatus.InvalidPosition)]
    [InlineData(-1, 0.0, "none", null, BookmarkStatus.InvalidPosition)]
    [InlineData(0, double.NaN, "none", null, BookmarkStatus.InvalidPosition)]
    [InlineData(0, 0.0, null, null, BookmarkStatus.InvalidAnchor)]
    [InlineData(0, 0.0, "koreader", "/body/DocFragment[2]", BookmarkStatus.InvalidAnchor)]
    [InlineData(0, 0.0, "cfi", "not a cfi", BookmarkStatus.InvalidAnchor)]
    [InlineData(0, 0.0, "none", Cfi, BookmarkStatus.InvalidAnchor)]
    public void Add_Invalid_IsRefused_AndStoresNothing(int index, double progression, string kind, string anchor, BookmarkStatus expected)
    {
        ImportedIds book = AddEpub("a.epub");
        AnchorKind? anchorKind = kind switch
        {
            "none" => AnchorKind.None,
            "cfi" => AnchorKind.Cfi,
            "koreader" => AnchorKind.KoReaderXPointer,
            _ => null,
        };

        Assert.Equal(expected, _service.Add(book.BookId, book.FileId, _alice, Edit(index, progression, anchorKind, anchor)).Status);
        Assert.Empty(_service.List(book.BookId, book.FileId, _alice));
    }

    [Fact]
    public void Add_TooLongASnippet_IsRefused()
    {
        ImportedIds book = AddEpub("a.epub");

        Assert.Equal(BookmarkStatus.InvalidSnippet,
            _service.Add(book.BookId, book.FileId, _alice, Edit(0, 0, snippet: new string('a', BookmarkService.MaxSnippet + 1))).Status);
        Assert.Equal(BookmarkStatus.Success,
            _service.Add(book.BookId, book.FileId, _alice, Edit(0, 0, snippet: new string('a', BookmarkService.MaxSnippet))).Status);
    }

    [Fact]
    public void FilesTheUserCantSee_OrOfAnotherBook_AreNotFound()
    {
        ImportedIds book = AddEpub("a.epub");
        ImportedIds other = AddEpub("b.epub");
        ImportedIds bobs = AddEpub("c.epub", privateTo: _bob.Id);

        Assert.Null(_service.List(bobs.BookId, bobs.FileId, _alice));
        Assert.Null(_service.List(book.BookId, other.FileId, _alice));
        Assert.Null(_service.List(999, book.FileId, _alice));
        Assert.Equal(BookmarkStatus.NotFound, _service.Add(bobs.BookId, bobs.FileId, _alice, Edit(0, 0)).Status);
        Assert.Equal(BookmarkStatus.NotFound, _service.Add(book.BookId, other.FileId, _alice, Edit(0, 0)).Status);
        Assert.Equal(BookmarkStatus.Success, _service.Add(bobs.BookId, bobs.FileId, _bob, Edit(0, 0)).Status);
    }

    [Fact]
    public void Lists_ArePerUser_AndPerFile()
    {
        ImportedIds book = AddEpub("a.epub");
        long mobi = AddFile(book, "a.mobi", FileFormat.Mobi);
        long mine = _service.Add(book.BookId, book.FileId, _alice, Edit(0, 0)).Bookmark.Id;
        _service.Add(book.BookId, book.FileId, _bob, Edit(0, 0));
        long inMobi = _service.Add(book.BookId, mobi, _alice, Edit(0, 0)).Bookmark.Id;

        Assert.Equal(mine, Assert.Single(_service.List(book.BookId, book.FileId, _alice)).Id);
        Assert.Equal(inMobi, Assert.Single(_service.List(book.BookId, mobi, _alice)).Id);
    }

    [Fact]
    public void Remove_TakesTheUsersOwn_AndNothingElse()
    {
        ImportedIds book = AddEpub("a.epub");
        ImportedIds other = AddEpub("b.epub");
        long mine = _service.Add(book.BookId, book.FileId, _alice, Edit(0, 0)).Bookmark.Id;
        long bobs = _service.Add(book.BookId, book.FileId, _bob, Edit(0, 0)).Bookmark.Id;

        Assert.Equal(BookmarkStatus.NotFound, _service.Remove(book.BookId, book.FileId, bobs, _alice));
        Assert.Equal(BookmarkStatus.NotFound, _service.Remove(other.BookId, other.FileId, mine, _alice));
        Assert.Equal(BookmarkStatus.Success, _service.Remove(book.BookId, book.FileId, mine, _alice));
        Assert.Equal(BookmarkStatus.NotFound, _service.Remove(book.BookId, book.FileId, mine, _alice));

        Assert.Empty(_service.List(book.BookId, book.FileId, _alice));
        Assert.Single(_service.List(book.BookId, book.FileId, _bob));
    }

    private static BookmarkEdit Edit(int index, double progression, AnchorKind? kind = AnchorKind.None, string anchor = null, string snippet = null)
    {
        return new BookmarkEdit { ResourceIndex = index, Progression = progression, AnchorKind = kind, Anchor = anchor, Snippet = snippet };
    }

    private ImportedIds AddEpub(string path, long? privateTo = null)
    {
        return new ImportRepository(_db.ConnectionManager).Import(ImportRepositoryTests.NewBook(_library, path, "A", "S", privateTo));
    }

    private ImportedIds Add(string path, FileFormat format, params long[] sizes)
    {
        ImportData data = ImportRepositoryTests.NewBook(_library, path, "A", "S");
        data.Format = format;
        data.Resources.Clear();
        for (int i = 0; i < sizes.Length; i++)
        {
            data.Resources.Add(new StoredFileResourceData { ResourceIndex = i, SizeBytes = sizes[i] });
        }
        return new ImportRepository(_db.ConnectionManager).Import(data);
    }

    // Another file in the same edition (a second format).
    private long AddFile(ImportedIds ids, string path, FileFormat format)
    {
        ImportData data = new ImportData
        {
            Format = format,
            ExistingBookId = ids.BookId,
            ExistingEditionId = ids.EditionId,
            StoredFile = new StoredFileData { LibraryId = _library, RelativePath = path, Sha256 = path, KoreaderMd5 = "m", SizeBytes = 1, ModifiedAt = 1 },
        };
        return new ImportRepository(_db.ConnectionManager).Import(data).FileId;
    }
}
