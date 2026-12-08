using System.Collections.Generic;
using Armaria.Server.DataAccess;
using Armaria.Server.DataAccess.Data;
using Xunit;

namespace Armaria.UnitTests.DataAccess;

public sealed class LookupRepositoryTests
{
    [Fact]
    public void Import_SetsPendingOrNoIsbn()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        long library = ImportRepositoryTests.AddLibrary(db);

        ImportedIds withIsbn = LookupTestBooks.Add(db, library, "a.epub", "9780765311788");
        ImportedIds without = LookupTestBooks.Add(db, library, "b.pdf", null);

        Assert.Equal("pending|", ImportRepositoryTests.Query(db, $"SELECT lookup_state || '|' || IFNULL(lookup_at, '') FROM edition WHERE id = {withIsbn.EditionId}"));
        Assert.Equal("no_isbn", ImportRepositoryTests.Query(db, $"SELECT lookup_state FROM edition WHERE id = {without.EditionId}"));
    }

    [Fact]
    public void GetPending_OldestFirst_UpToTheLimit_WithCoverFlag()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        long library = ImportRepositoryTests.AddLibrary(db);
        ImportedIds first = LookupTestBooks.Add(db, library, "a.epub", LookupTestBooks.Isbn(1), withCover: true);
        ImportedIds second = LookupTestBooks.Add(db, library, "b.epub", LookupTestBooks.Isbn(2));
        LookupTestBooks.Add(db, library, "c.epub", LookupTestBooks.Isbn(3));
        LookupRepository repository = new LookupRepository(db.ConnectionManager);

        List<LookupCandidateData> pending = repository.GetPending(2);

        Assert.Equal(2, pending.Count);
        Assert.Equal(first.EditionId, pending[0].EditionId);
        Assert.Equal(first.BookId, pending[0].BookId);
        Assert.Equal(LookupTestBooks.Isbn(1), pending[0].Isbn);
        Assert.True(pending[0].HasCover);
        Assert.Equal(second.EditionId, pending[1].EditionId);
        Assert.False(pending[1].HasCover);
    }

    [Fact]
    public void RetryFailed_PutsFailedBackToPending()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        long library = ImportRepositoryTests.AddLibrary(db);
        ImportedIds failed = LookupTestBooks.Add(db, library, "a.epub", LookupTestBooks.Isbn(1));
        ImportedIds notFound = LookupTestBooks.Add(db, library, "b.epub", LookupTestBooks.Isbn(2));
        LookupRepository repository = new LookupRepository(db.ConnectionManager);
        repository.SetState(new[] { failed.EditionId }, LookupState.Failed, 5);
        repository.SetState(new[] { notFound.EditionId }, LookupState.NotFound, 5);

        Assert.Equal(1, repository.RetryFailed());

        Assert.Equal("pending", ImportRepositoryTests.Query(db, $"SELECT lookup_state FROM edition WHERE id = {failed.EditionId}"));
        Assert.Equal("not_found|5", ImportRepositoryTests.Query(db, $"SELECT lookup_state || '|' || lookup_at FROM edition WHERE id = {notFound.EditionId}"));
    }

    [Fact]
    public void Fill_EditionGone_ReturnsFalse_AndWritesNothing()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        LookupRepository repository = new LookupRepository(db.ConnectionManager);
        LookupFillData fill = new LookupFillData
        {
            EditionId = 999,
            Cover = new CoverData { PublicId = new string('f', 32), Source = CoverSource.Online, Width = 1, Height = 1 },
        };
        fill.Genres.Add("Fantasy");

        Assert.False(repository.Fill(fill, LookupState.Matched, 5));
        Assert.Equal("0", ImportRepositoryTests.Query(db, "SELECT COUNT(*) FROM cover"));
        Assert.Equal("0", ImportRepositoryTests.Query(db, "SELECT COUNT(*) FROM genre"));
    }

    [Fact]
    public void Fill_EditionAlreadyHasACover_LeavesTheNewOneUnused()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        long library = ImportRepositoryTests.AddLibrary(db);
        ImportedIds ids = LookupTestBooks.Add(db, library, "a.epub", LookupTestBooks.Isbn(1), withCover: true);
        LookupFillData fill = new LookupFillData
        {
            EditionId = ids.EditionId,
            Cover = new CoverData { PublicId = new string('f', 32), Source = CoverSource.Online, Width = 1, Height = 1 },
        };

        Assert.True(new LookupRepository(db.ConnectionManager).Fill(fill, LookupState.Matched, 5));

        Assert.Equal(0, fill.Cover.Id);
        Assert.Equal("1", ImportRepositoryTests.Query(db, "SELECT COUNT(*) FROM cover"));
    }

    [Fact]
    public void Fill_WhitespaceDescription_CountsAsAGap()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        long library = ImportRepositoryTests.AddLibrary(db);
        ImportedIds ids = LookupTestBooks.Add(db, library, "a.epub", LookupTestBooks.Isbn(1), description: "  ");

        new LookupRepository(db.ConnectionManager).Fill(new LookupFillData { EditionId = ids.EditionId, Description = "Found." }, LookupState.Matched, 5);

        Assert.Equal("Found.", ImportRepositoryTests.Query(db, $"SELECT description FROM book WHERE id = {ids.BookId}"));
    }
}
