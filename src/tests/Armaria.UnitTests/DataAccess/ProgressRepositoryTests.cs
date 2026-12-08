using System;
using Armaria.Server.DataAccess;
using Armaria.Server.DataAccess.Data;
using Xunit;

namespace Armaria.UnitTests.DataAccess;

// Most recent wins, with times given directly: the app's writes are stamped on arrival and
// can't be older, but KOReader sync and the offline queue bring their own times
// through these same writes.
public sealed class ProgressRepositoryTests : IDisposable
{
    private readonly InMemoryDatabase _db = new InMemoryDatabase();
    private readonly ProgressRepository _progress;
    private readonly long _user;
    private readonly ImportedIds _book;

    public ProgressRepositoryTests()
    {
        _progress = new ProgressRepository(_db.ConnectionManager);
        long library = ImportRepositoryTests.AddLibrary(_db);
        _user = new UserRepository(_db.ConnectionManager).Add(new UserData { Username = "u", PasswordHash = "h", Role = UserRole.User });
        _book = new ImportRepository(_db.ConnectionManager).Import(ImportRepositoryTests.NewBook(library, "a.epub", "A", "S"));
    }

    public void Dispose()
    {
        _db.Dispose();
    }

    [Fact]
    public void OlderPosition_IsStale_AndLeavesTheNewerOne()
    {
        Assert.Equal(ProgressWrite.Saved, _progress.SavePosition(_user, _book.BookId, At(2000, 1)));

        Assert.Equal(ProgressWrite.Stale, _progress.SavePosition(_user, _book.BookId, At(1000, 0)));
        Assert.Equal(ProgressWrite.Saved, _progress.SavePosition(_user, _book.BookId, At(2000, 0)));

        PositionData stored = Assert.Single(_progress.Get(_book.BookId, _user).Positions);
        Assert.Equal((2000L, 0), (stored.ReadAt, stored.ResourceIndex));
    }

    [Fact]
    public void Unread_RejectsWhatCameBeforeTheClear_AndAcceptsWhatCameAfter()
    {
        _progress.SavePosition(_user, _book.BookId, At(1000, 1));
        _progress.SetStatus(_user, _book.BookId, ReadingStatus.Unread, 3000);

        // A queued page turn and a queued "finished" from before the clear.
        Assert.Equal(ProgressWrite.Stale, _progress.SavePosition(_user, _book.BookId, At(2000, 1)));
        Assert.Equal(ProgressWrite.Stale, _progress.SetStatus(_user, _book.BookId, ReadingStatus.Finished, 2500));
        Assert.Empty(_progress.Get(_book.BookId, _user).Positions);
        Assert.Equal(ReadingStatus.Unread, _progress.Get(_book.BookId, _user).State.Status);

        Assert.Equal(ProgressWrite.Saved, _progress.SavePosition(_user, _book.BookId, At(4000, 0)));
        ReadingStateData state = _progress.Get(_book.BookId, _user).State;
        Assert.Equal((ReadingStatus.InProgress, (long?)4000), (state.Status, state.StartedAt));
    }

    [Fact]
    public void LateClear_KeepsReadingThatCameAfterIt()
    {
        // Reading since 1000; marked unread offline at 2000; read elsewhere at 3000; the
        // clear arrives later. (Had the status itself changed after 2000, say finished at
        // 2500, the clear would be the older change and lose.)
        _progress.SavePosition(_user, _book.BookId, At(1000, 0));
        _progress.SavePosition(_user, _book.BookId, At(3000, 1));

        Assert.Equal(ProgressWrite.Saved, _progress.SetStatus(_user, _book.BookId, ReadingStatus.Unread, 2000));

        BookProgressData progress = _progress.Get(_book.BookId, _user);
        Assert.Equal(3000L, Assert.Single(progress.Positions).ReadAt);
        Assert.Equal((ReadingStatus.InProgress, (long?)3000), (progress.State.Status, progress.State.StartedAt));
    }

    [Fact]
    public void OlderStatusChange_IsStale()
    {
        _progress.SetStatus(_user, _book.BookId, ReadingStatus.Finished, 2000);

        Assert.Equal(ProgressWrite.Stale, _progress.SetStatus(_user, _book.BookId, ReadingStatus.Unread, 1000));
        Assert.Equal(ProgressWrite.Stale, _progress.StartOver(_user, _book.BookId, At(1500, 0)));
        Assert.Equal(ReadingStatus.Finished, _progress.Get(_book.BookId, _user).State.Status);
    }

    [Fact]
    public void SetStatus_InProgress_Throws()
    {
        Assert.Throws<ArgumentException>(() => _progress.SetStatus(_user, _book.BookId, ReadingStatus.InProgress, 1000));
    }

    private PositionData At(long readAt, int index)
    {
        return new PositionData { EditionId = _book.EditionId, FileId = _book.FileId, ResourceIndex = index, AnchorKind = AnchorKind.None, ReadAt = readAt };
    }
}
