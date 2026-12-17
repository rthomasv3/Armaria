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

// The service over the real repositories on in-memory SQLite, so validation, the total
// progression, the status rules and visibility are tested
// together.
public sealed class ProgressServiceTests : IDisposable
{
    private readonly InMemoryDatabase _db = new InMemoryDatabase();
    private readonly FakeLiveHints _hints = new FakeLiveHints();
    private readonly FakeTimeProvider _time = new FakeTimeProvider();
    private readonly ProgressService _service;
    private readonly long _library;
    private readonly UserData _alice;
    private readonly UserData _bob;
    private readonly DeviceData _phone;

    public ProgressServiceTests()
    {
        _library = ImportRepositoryTests.AddLibrary(_db);
        _service = new ProgressService(new ProgressRepository(_db.ConnectionManager), new BookRepository(_db.ConnectionManager), _time, _hints,
            new KoReaderConverter(new KoSyncRepository(_db.ConnectionManager), new FakeFileSystem()));
        UserRepository users = new UserRepository(_db.ConnectionManager);
        _alice = new UserData { Username = "alice", PasswordHash = "h", Role = UserRole.User };
        _alice.Id = users.Add(_alice);
        _bob = new UserData { Username = "bob", PasswordHash = "h", Role = UserRole.User };
        _bob.Id = users.Add(_bob);
        _phone = new DeviceData { UserId = _alice.Id, Name = "Phone", Type = DeviceType.App, InstallId = "phone" };
        _phone.Id = new DeviceRepository(_db.ConnectionManager).Add(_phone);
    }

    public void Dispose()
    {
        _db.Dispose();
    }

    [Fact]
    public void GetProgress_Untouched_IsUnreadWithNoPositions_AndUnknownBooksAreNotFound()
    {
        ImportedIds book = AddEpub("a.epub");

        BookProgressData progress = _service.GetProgress(book.BookId, _alice);

        Assert.Null(progress.State);
        Assert.Empty(progress.Positions);
        Assert.Null(_service.GetProgress(999, _alice));
    }

    [Fact]
    public void SavePosition_StoresIt_WithTheServersTotal_TimeAndDevice_StartsTheBook_AndHints()
    {
        ImportedIds book = AddEpub("a.epub");

        ProgressResult result = _service.SavePosition(book.BookId, book.EditionId, _alice, _phone, Edit(book.FileId, 1, 0.5, AnchorKind.Cfi, "epubcfi(/6/4!/4/2/1:0)"));

        Assert.Equal(ProgressStatus.Success, result.Status);
        PositionData position = Assert.Single(result.Progress.Positions);
        Assert.Equal((book.EditionId, book.FileId, 1, 0.5), (position.EditionId, position.FileId, position.ResourceIndex, position.Progression));
        // Resources of 100 and 200 bytes: 100 + half of 200, out of 300.
        Assert.Equal(200.0 / 300, position.TotalProgression.Value, 6);
        Assert.Equal((AnchorKind.Cfi, "epubcfi(/6/4!/4/2/1:0)"), (position.AnchorKind, position.Anchor));
        Assert.Equal((_time.NowMs, "Phone"), (position.ReadAt, position.DeviceName));
        Assert.Equal((ReadingStatus.InProgress, (long?)_time.NowMs), (result.Progress.State.Status, result.Progress.State.StartedAt));
        Assert.Equal((_alice.Id, book.BookId), Assert.Single(_hints.Progress));
        // The hint names the device the place came from.
        Assert.Equal(_phone.Id, Assert.Single(_hints.ProgressDevices));
    }

    [Fact]
    public void AStatusChange_HintsWithoutNamingADevice()
    {
        ImportedIds book = AddEpub("a.epub");

        _service.SetStatus(book.BookId, _alice, ReadingStatus.Finished);
        _service.StartOver(book.BookId, _alice, _phone, null);

        Assert.Equal(new long?[] { null, null }, _hints.ProgressDevices);
    }

    [Fact]
    public void SavePosition_Again_ReplacesIt_AndKeepsWhenTheBookWasStarted()
    {
        ImportedIds book = AddEpub("a.epub");
        long started = _time.NowMs;
        Save(book, 0, 0.2);
        _time.Advance(TimeSpan.FromMinutes(5));

        ProgressResult result = Save(book, 1, 0.1);

        PositionData position = Assert.Single(result.Progress.Positions);
        Assert.Equal((1, _time.NowMs), (position.ResourceIndex, position.ReadAt));
        Assert.Equal(started, result.Progress.State.StartedAt);
    }

    [Fact]
    public void SavePosition_RejectsWhatDoesntFit_WithoutSavingOrHinting()
    {
        ImportedIds book = AddEpub("a.epub");
        ImportedIds other = AddEpub("other.epub");

        Assert.Equal(ProgressStatus.InvalidFile, _service.SavePosition(book.BookId, book.EditionId, _alice, _phone, Edit(other.FileId)).Status);
        Assert.Equal(ProgressStatus.NotFound, _service.SavePosition(book.BookId, 999, _alice, _phone, Edit(book.FileId)).Status);
        Assert.Equal(ProgressStatus.NotFound, _service.SavePosition(999, book.EditionId, _alice, _phone, Edit(book.FileId)).Status);
        Assert.Equal(ProgressStatus.InvalidPosition, _service.SavePosition(book.BookId, book.EditionId, _alice, _phone, Edit(book.FileId, 0, 1.5)).Status);
        Assert.Equal(ProgressStatus.InvalidPosition, _service.SavePosition(book.BookId, book.EditionId, _alice, _phone, Edit(book.FileId, 0, double.NaN)).Status);
        Assert.Equal(ProgressStatus.InvalidPosition, _service.SavePosition(book.BookId, book.EditionId, _alice, _phone, Edit(book.FileId, 2)).Status);
        Assert.Equal(ProgressStatus.InvalidPosition, _service.SavePosition(book.BookId, book.EditionId, _alice, _phone, Edit(book.FileId, -1)).Status);
        Assert.Equal(ProgressStatus.InvalidAnchor, _service.SavePosition(book.BookId, book.EditionId, _alice, _phone, Edit(book.FileId, 0, 0, AnchorKind.None, "epubcfi(/6/2)")).Status);
        Assert.Equal(ProgressStatus.InvalidAnchor, _service.SavePosition(book.BookId, book.EditionId, _alice, _phone, Edit(book.FileId, 0, 0, AnchorKind.Cfi, "/6/2")).Status);
        Assert.Equal(ProgressStatus.InvalidAnchor, _service.SavePosition(book.BookId, book.EditionId, _alice, _phone, Edit(book.FileId, 0, 0, AnchorKind.Cfi, null)).Status);
        Assert.Equal(ProgressStatus.InvalidAnchor, _service.SavePosition(book.BookId, book.EditionId, _alice, _phone, Edit(book.FileId, 0, 0, AnchorKind.KoReaderXPointer, "/body/DocFragment[2].0")).Status);
        Assert.Equal(ProgressStatus.InvalidAnchor, _service.SavePosition(book.BookId, book.EditionId, _alice, _phone, Edit(book.FileId, 0, 0, null, null)).Status);

        Assert.Empty(_service.GetProgress(book.BookId, _alice).Positions);
        Assert.Null(_service.GetProgress(book.BookId, _alice).State);
        Assert.Empty(_hints.Progress);
    }

    [Fact]
    public void Pdf_PositionsArePages_AndTheLastPageIsTheWholeBook()
    {
        ImportedIds pdf = Add("a.pdf", FileFormat.Pdf, 1, 1, 1, 1);

        Assert.Equal(0.25, Save(pdf, 0, 0).Progress.Positions[0].TotalProgression);
        Assert.Equal(1.0, Save(pdf, 3, 0).Progress.Positions[0].TotalProgression);
        Assert.Equal(ProgressStatus.InvalidPosition, _service.SavePosition(pdf.BookId, pdf.EditionId, _alice, _phone, Edit(pdf.FileId, 1, 0.5)).Status);
        Assert.Equal(ProgressStatus.InvalidAnchor, _service.SavePosition(pdf.BookId, pdf.EditionId, _alice, _phone, Edit(pdf.FileId, 1, 0, AnchorKind.Cfi, "epubcfi(/6/2)")).Status);
    }

    [Fact]
    public void MarkFinished_KeepsThePositionAndStartDate_AndTheFirstFinishDate()
    {
        ImportedIds book = AddEpub("a.epub");
        long started = _time.NowMs;
        Save(book, 1, 0.9);
        _time.Advance(TimeSpan.FromHours(1));
        long finished = _time.NowMs;

        ProgressResult result = _service.SetStatus(book.BookId, _alice, ReadingStatus.Finished);

        Assert.Equal(ProgressStatus.Success, result.Status);
        Assert.Equal((ReadingStatus.Finished, (long?)started, finished), (result.Progress.State.Status, result.Progress.State.StartedAt, result.Progress.State.ChangedAt));
        Assert.Equal((1, 0.9), (result.Progress.Positions[0].ResourceIndex, result.Progress.Positions[0].Progression));
        _time.Advance(TimeSpan.FromHours(1));
        Assert.Equal(finished, _service.SetStatus(book.BookId, _alice, ReadingStatus.Finished).Progress.State.ChangedAt);
    }

    [Fact]
    public void MarkFinished_NeverOpened_HasNoStartDate()
    {
        ImportedIds book = AddEpub("a.epub");

        ProgressResult result = _service.SetStatus(book.BookId, _alice, ReadingStatus.Finished);

        Assert.Equal((ReadingStatus.Finished, (long?)null), (result.Progress.State.Status, result.Progress.State.StartedAt));
        Assert.Empty(result.Progress.Positions);
    }

    [Fact]
    public void Finished_IsSticky_ReadingMovesThePositionButNotTheStatus()
    {
        // Read to the end on the phone, then a stale device flips a page at the old spot.
        ImportedIds book = AddEpub("a.epub");
        Save(book, 1, 1);
        _service.SetStatus(book.BookId, _alice, ReadingStatus.Finished);
        _time.Advance(TimeSpan.FromMinutes(1));

        ProgressResult result = Save(book, 0, 0.3);

        Assert.Equal(ReadingStatus.Finished, result.Progress.State.Status);
        Assert.Equal((0, 0.3), (result.Progress.Positions[0].ResourceIndex, result.Progress.Positions[0].Progression));
    }

    [Fact]
    public void MarkUnread_ClearsEveryEdition_ThenReadingStartsTheBookAgain()
    {
        ImportedIds book = AddEpub("a.epub");
        ImportedIds second = AddEdition(book.BookId, "a-illustrated.epub", "Illustrated");
        Save(book, 1, 0.5);
        Save(second, 0, 0.2);
        _time.Advance(TimeSpan.FromMinutes(1));

        ProgressResult cleared = _service.SetStatus(book.BookId, _alice, ReadingStatus.Unread);

        Assert.Equal(ProgressStatus.Success, cleared.Status);
        Assert.Empty(cleared.Progress.Positions);
        Assert.Equal((ReadingStatus.Unread, (long?)null, _time.NowMs), (cleared.Progress.State.Status, cleared.Progress.State.StartedAt, cleared.Progress.State.ChangedAt));

        _time.Advance(TimeSpan.FromMinutes(1));
        ProgressResult again = Save(book, 0, 0);
        Assert.Equal((ReadingStatus.InProgress, (long?)_time.NowMs), (again.Progress.State.Status, again.Progress.State.StartedAt));
    }

    [Fact]
    public void MarkUnread_OnlyClearsThatUsersProgress()
    {
        ImportedIds book = AddEpub("a.epub");
        Save(book, 1, 0.5);
        _service.SavePosition(book.BookId, book.EditionId, _bob, null, Edit(book.FileId, 0, 0.4));

        _service.SetStatus(book.BookId, _alice, ReadingStatus.Unread);

        BookProgressData bobs = _service.GetProgress(book.BookId, _bob);
        Assert.Equal(ReadingStatus.InProgress, bobs.State.Status);
        Assert.Null(Assert.Single(bobs.Positions).DeviceName);
    }

    [Fact]
    public void SetStatus_InProgress_IsRefused()
    {
        ImportedIds book = AddEpub("a.epub");

        Assert.Equal(ProgressStatus.InvalidStatus, _service.SetStatus(book.BookId, _alice, ReadingStatus.InProgress).Status);
        Assert.Equal(ProgressStatus.NotFound, _service.SetStatus(999, _alice, ReadingStatus.Finished).Status);
        Assert.Empty(_hints.Progress);
    }

    [Fact]
    public void StartOver_GoesBackToTheStartOfTheMostRecentEdition_AsANewStart()
    {
        ImportedIds book = AddEpub("a.epub");
        ImportedIds second = AddEdition(book.BookId, "a-illustrated.epub", "Illustrated");
        Save(second, 1, 0.5);
        _time.Advance(TimeSpan.FromMinutes(1));
        Save(book, 1, 1);
        _service.SetStatus(book.BookId, _alice, ReadingStatus.Finished);
        _time.Advance(TimeSpan.FromDays(30));

        ProgressResult result = _service.StartOver(book.BookId, _alice, _phone, null);

        Assert.Equal(ProgressStatus.Success, result.Status);
        PositionData first = result.Progress.Positions[0];
        Assert.Equal((book.EditionId, book.FileId, 0, 0.0, 0.0), (first.EditionId, first.FileId, first.ResourceIndex, first.Progression, first.TotalProgression.Value));
        Assert.Equal((AnchorKind.None, _time.NowMs), (first.AnchorKind, first.ReadAt));
        Assert.Equal((ReadingStatus.InProgress, (long?)_time.NowMs), (result.Progress.State.Status, result.Progress.State.StartedAt));
        // The other edition's place is kept.
        Assert.Equal((second.EditionId, 1), (result.Progress.Positions[1].EditionId, result.Progress.Positions[1].ResourceIndex));
    }

    [Fact]
    public void StartOver_NeverRead_UsesTheFirstEdition_AndTheBestFormat()
    {
        ImportedIds pdf = Add("a.pdf", FileFormat.Pdf, 1, 1);
        long epub = AddFile(pdf, "a.epub", FileFormat.Epub);

        ProgressResult result = _service.StartOver(pdf.BookId, _alice, _phone, null);

        Assert.Equal((pdf.EditionId, epub), (result.Progress.Positions[0].EditionId, result.Progress.Positions[0].FileId));
        Assert.Equal(ProgressStatus.NotFound, _service.StartOver(pdf.BookId, _alice, _phone, 999).Status);
    }

    [Fact]
    public void SaveResources_GivesMobiItsTotal_OnlyOnce()
    {
        ImportedIds mobi = Add("a.mobi", FileFormat.Mobi);
        Assert.Null(Save(mobi, 1, 0).Progress.Positions[0].TotalProgression);

        Assert.Equal(ProgressStatus.Success, _service.SaveResources(mobi.BookId, mobi.FileId, _alice, new List<long> { 100, 300 }));

        Assert.Equal(0.25, Save(mobi, 1, 0).Progress.Positions[0].TotalProgression);
        Assert.Equal(ProgressStatus.Success, _service.SaveResources(mobi.BookId, mobi.FileId, _alice, new List<long> { 100, 300 }));
        Assert.Equal(ProgressStatus.ResourcesDiffer, _service.SaveResources(mobi.BookId, mobi.FileId, _alice, new List<long> { 100, 301 }));
        Assert.Equal(ProgressStatus.InvalidPosition, _service.SavePosition(mobi.BookId, mobi.EditionId, _alice, _phone, Edit(mobi.FileId, 2)).Status);
    }

    [Fact]
    public void SaveResources_RefusesOtherFormatsAndBadLists()
    {
        ImportedIds epub = AddEpub("a.epub");
        ImportedIds azw3 = Add("a.azw3", FileFormat.Azw3);

        Assert.Equal(ProgressStatus.NotSectioned, _service.SaveResources(epub.BookId, epub.FileId, _alice, new List<long> { 1 }));
        Assert.Equal(ProgressStatus.InvalidSizes, _service.SaveResources(azw3.BookId, azw3.FileId, _alice, new List<long>()));
        Assert.Equal(ProgressStatus.InvalidSizes, _service.SaveResources(azw3.BookId, azw3.FileId, _alice, null));
        Assert.Equal(ProgressStatus.InvalidSizes, _service.SaveResources(azw3.BookId, azw3.FileId, _alice, new List<long> { 5, -1 }));
        Assert.Equal(ProgressStatus.NotFound, _service.SaveResources(999, azw3.FileId, _alice, new List<long> { 1 }));
        Assert.Equal(ProgressStatus.NotFound, _service.SaveResources(epub.BookId, azw3.FileId, _alice, new List<long> { 1 }));
    }

    [Fact]
    public void ReadingTime_TextLengthAndSpeed_ComeBackWithTheMinutesLeft()
    {
        ImportedIds book = AddEpub("a.epub");
        PositionEdit edit = Edit(book.FileId, 1, 0.5);
        edit.TextLength = 280_000;
        edit.CharsPerMinute = 2000;
        edit.SpeedMinutes = 12;

        ProgressResult result = _service.SavePosition(book.BookId, book.EditionId, _alice, _phone, edit);

        Assert.Equal(ProgressStatus.Success, result.Status);
        PositionData position = Assert.Single(result.Progress.Positions);
        Assert.Equal(280_000, position.TextLength);
        Assert.Equal((2000.0, 12.0, _time.NowMs), (result.Progress.Speed.CharsPerMinute, result.Progress.Speed.Minutes, result.Progress.Speed.UpdatedAt));
        // A third of 280,000 characters left at 2,000 a minute.
        Assert.Equal(280_000.0 / 3 / 2000, ReadingTime.MinutesLeft(position.TotalProgression, position.TextLength, result.Progress.Speed).Value, 6);
        // Bob hasn't been measured.
        Assert.Null(_service.GetProgress(book.BookId, _bob).Speed);
    }

    [Fact]
    public void ReadingTime_PositionsWithoutThem_KeepWhatWasSaved()
    {
        ImportedIds book = AddEpub("a.epub");
        PositionEdit edit = Edit(book.FileId, 0, 0.1);
        edit.TextLength = 5000;
        edit.CharsPerMinute = 1800;
        edit.SpeedMinutes = 4;
        _service.SavePosition(book.BookId, book.EditionId, _alice, _phone, edit);

        ProgressResult result = Save(book, 1, 0.2);

        Assert.Equal(5000, result.Progress.Positions[0].TextLength);
        Assert.Equal(1800, result.Progress.Speed.CharsPerMinute);
    }

    [Fact]
    public void ReadingTime_Pdf_TakesATextLength_AndCountsByPages()
    {
        ImportedIds pdf = Add("a.pdf", FileFormat.Pdf, 1, 1, 1, 1);
        PositionEdit edit = Edit(pdf.FileId, 1, 0);
        edit.TextLength = 8000;

        ProgressResult result = _service.SavePosition(pdf.BookId, pdf.EditionId, _alice, _phone, edit);

        Assert.Equal(ProgressStatus.Success, result.Status);
        PositionData position = Assert.Single(result.Progress.Positions);
        Assert.Equal(8000, position.TextLength);
        // Two of four pages read: half of 8,000 characters at the default speed.
        Assert.Equal(4000 / ReadingTime.DefaultCharsPerMinute, ReadingTime.MinutesLeft(position.TotalProgression, position.TextLength, null).Value, 6);
    }

    [Fact]
    public void ReadingTime_RejectsWhatDoesntFit_WithoutSaving()
    {
        ImportedIds book = AddEpub("a.epub");
        ImportedIds cbz = Add("a.cbz", FileFormat.Cbz, 1, 1);

        Assert.Equal(ProgressStatus.InvalidTextLength, SaveWith(book, e => e.TextLength = 0));
        Assert.Equal(ProgressStatus.InvalidTextLength, SaveWith(book, e => e.TextLength = ReadingTime.MaxTextLength + 1));
        Assert.Equal(ProgressStatus.InvalidTextLength, SaveWith(cbz, e => e.TextLength = 100));
        Assert.Equal(ProgressStatus.InvalidSpeed, SaveWith(book, e => e.CharsPerMinute = 1500));
        Assert.Equal(ProgressStatus.InvalidSpeed, SaveWith(book, e => e.SpeedMinutes = 3));
        Assert.Equal(ProgressStatus.InvalidSpeed, SaveWith(book, e => (e.CharsPerMinute, e.SpeedMinutes) = (50, 3)));
        Assert.Equal(ProgressStatus.InvalidSpeed, SaveWith(book, e => (e.CharsPerMinute, e.SpeedMinutes) = (double.NaN, 3)));
        Assert.Equal(ProgressStatus.InvalidSpeed, SaveWith(book, e => (e.CharsPerMinute, e.SpeedMinutes) = (1500, -1)));

        Assert.Empty(_service.GetProgress(book.BookId, _alice).Positions);
        Assert.Null(_service.GetProgress(book.BookId, _alice).Speed);
    }

    // An EPUB in a Comics library is read by page, like a CBZ; in a Books library, by chapter.
    [Fact]
    public void AComicEpub_IsReadByPage()
    {
        long comics = new LibraryRepository(_db.ConnectionManager).Add(new LibraryData { Name = "Comics", RootPath = "/c", Type = LibraryType.Comics });
        ImportData data = ImportRepositoryTests.NewBook(comics, "Harbor/Harbor v01.epub", "A", "S");
        data.Resources.Clear();
        for (int i = 0; i < 4; i++)
        {
            data.Resources.Add(new StoredFileResourceData { ResourceIndex = i, SizeBytes = 1, EntryName = $"i-{i}.jpg", Width = 985, Height = 1400 });
        }
        ImportedIds comic = new ImportRepository(_db.ConnectionManager).Import(data);
        ImportedIds book = Add("b.epub", FileFormat.Epub, 1, 1, 1, 1);

        Assert.Equal(0.5, Assert.Single(Save(comic, 1, 0).Progress.Positions).TotalProgression);
        Assert.Equal(ProgressStatus.InvalidPosition, SaveWith(comic, e => e.Progression = 0.5));
        Assert.Equal(ProgressStatus.InvalidAnchor, SaveWith(comic, e => (e.AnchorKind, e.Anchor) = (AnchorKind.Cfi, "epubcfi(/6/2!)")));
        Assert.Equal(ProgressStatus.InvalidTextLength, SaveWith(comic, e => e.TextLength = 100));

        Assert.Equal(0.375, Assert.Single(Save(book, 1, 0.5).Progress.Positions).TotalProgression);
    }

    [Fact]
    public void MinutesLeft_UsesTheDefaultSpeedUntilWarmedUp_AndNeedsTheTextLength()
    {
        ReadingSpeedData fresh = new ReadingSpeedData { CharsPerMinute = 5000, Minutes = 1 };
        ReadingSpeedData measured = new ReadingSpeedData { CharsPerMinute = 5000, Minutes = ReadingTime.WarmUpMinutes };

        Assert.Equal(14_000 / ReadingTime.DefaultCharsPerMinute, ReadingTime.MinutesLeft(0.5, 28_000, null));
        Assert.Equal(14_000 / ReadingTime.DefaultCharsPerMinute, ReadingTime.MinutesLeft(0.5, 28_000, fresh));
        Assert.Equal(2.8, ReadingTime.MinutesLeft(0.5, 28_000, measured));
        Assert.Equal(0, ReadingTime.MinutesLeft(1, 28_000, measured));
        Assert.Null(ReadingTime.MinutesLeft(0.5, null, measured));
        Assert.Null(ReadingTime.MinutesLeft(null, 28_000, measured));
    }

    // Clocks: a change queued offline is moved by the gap between the device's clock and the
    // server's as the queue is sent.
    [Theory]
    // The device's clock is right: the time stays.
    [InlineData(1_000, 5_000, 5_000, 1_000)]
    // The device runs an hour slow: an hour later.
    [InlineData(1_000, 5_000, 3_605_000, 3_601_000)]
    // The device runs an hour fast: an hour earlier.
    [InlineData(3_601_000, 3_605_000, 5_000, 1_000)]
    public void CorrectedTime_ShiftsByTheClockGap(long at, long sentAt, long now, long expected)
    {
        Assert.Equal(expected, ProgressService.CorrectedTime(new DeviceTime { At = at, SentAt = sentAt }, now));
    }

    [Fact]
    public void CorrectedTime_IsNowWithoutADeviceTime_AndNullForOneThatDoesntAddUp()
    {
        Assert.Equal(7_000, ProgressService.CorrectedTime(null, 7_000));
        Assert.Equal(7_000, ProgressService.CorrectedTime(new DeviceTime(), 7_000));
        Assert.Null(ProgressService.CorrectedTime(new DeviceTime { At = 1_000 }, 7_000));
        Assert.Null(ProgressService.CorrectedTime(new DeviceTime { SentAt = 1_000 }, 7_000));
        Assert.Null(ProgressService.CorrectedTime(new DeviceTime { At = 2_000, SentAt = 1_000 }, 7_000));
        Assert.Null(ProgressService.CorrectedTime(new DeviceTime { At = -1, SentAt = 1_000 }, 7_000));
        Assert.Null(ProgressService.CorrectedTime(new DeviceTime { At = 0, SentAt = long.MaxValue }, 7_000));
    }

    [Fact]
    public void QueuedPosition_IsStampedWithItsCorrectedTime()
    {
        ImportedIds book = AddEpub("a.epub");
        long now = _time.NowMs;

        // Read two hours ago by a device whose clock is ten minutes fast.
        long skew = 10 * 60_000;
        ProgressResult result = _service.SavePosition(book.BookId, book.EditionId, _alice, _phone,
            Queued(Edit(book.FileId, 1, 0.5), now - 2 * 3_600_000 + skew, now + skew));

        Assert.Equal(ProgressStatus.Success, result.Status);
        PositionData position = Assert.Single(result.Progress.Positions);
        Assert.Equal((now - 2 * 3_600_000, "Phone"), (position.ReadAt, position.DeviceName));
        Assert.Equal((long?)(now - 2 * 3_600_000), result.Progress.State.StartedAt);
    }

    [Fact]
    public void QueuedPosition_OlderThanReadingSavedSince_IsStale()
    {
        // Read offline on the phone yesterday; read on another device this morning.
        ImportedIds book = AddEpub("a.epub");
        long yesterday = _time.NowMs;
        _time.Advance(TimeSpan.FromDays(1));
        Save(book, 1, 0.9);
        _time.Advance(TimeSpan.FromHours(1));
        _hints.Progress.Clear();

        ProgressResult result = _service.SavePosition(book.BookId, book.EditionId, _alice, _phone,
            Queued(Edit(book.FileId, 1, 0.5), yesterday, _time.NowMs));

        Assert.Equal(ProgressStatus.Stale, result.Status);
        Assert.Equal(0.9, Assert.Single(_service.GetProgress(book.BookId, _alice).Positions).Progression);
        Assert.Empty(_hints.Progress);
    }

    [Fact]
    public void QueuedChanges_DatedBeforeMarkAsUnread_AreStale_AndOnesAfterItApply()
    {
        ImportedIds book = AddEpub("a.epub");
        long before = _time.NowMs;
        _time.Advance(TimeSpan.FromHours(1));
        _service.SetStatus(book.BookId, _alice, ReadingStatus.Unread);
        long after = _time.NowMs + 60_000;
        _time.Advance(TimeSpan.FromHours(1));
        long sent = _time.NowMs;

        Assert.Equal(ProgressStatus.Stale, _service.SavePosition(book.BookId, book.EditionId, _alice, _phone,
            Queued(Edit(book.FileId, 1, 0.5), before, sent)).Status);
        Assert.Equal(ProgressStatus.Stale, _service.SetStatus(book.BookId, _alice, ReadingStatus.Finished,
            new DeviceTime { At = before, SentAt = sent }).Status);
        Assert.Equal(ProgressStatus.Stale, _service.StartOver(book.BookId, _alice, _phone, null,
            new DeviceTime { At = before, SentAt = sent }).Status);
        Assert.Empty(_service.GetProgress(book.BookId, _alice).Positions);

        ProgressResult later = _service.SavePosition(book.BookId, book.EditionId, _alice, _phone,
            Queued(Edit(book.FileId, 1, 0.5), after, sent));
        Assert.Equal(ProgressStatus.Success, later.Status);
        Assert.Equal((ReadingStatus.InProgress, after), (later.Progress.State.Status, later.Progress.Positions[0].ReadAt));
    }

    [Fact]
    public void QueuedStatusAndStartOver_UseTheirCorrectedTimes()
    {
        ImportedIds book = AddEpub("a.epub");
        Save(book, 1, 0.5);
        _time.Advance(TimeSpan.FromHours(2));
        long finishedAt = _time.NowMs - 3_600_000;

        ProgressResult finished = _service.SetStatus(book.BookId, _alice, ReadingStatus.Finished,
            new DeviceTime { At = finishedAt, SentAt = _time.NowMs });
        Assert.Equal((ReadingStatus.Finished, finishedAt), (finished.Progress.State.Status, finished.Progress.State.ChangedAt));

        long startedAt = _time.NowMs - 60_000;
        ProgressResult started = _service.StartOver(book.BookId, _alice, _phone, null,
            new DeviceTime { At = startedAt, SentAt = _time.NowMs });
        Assert.Equal((ReadingStatus.InProgress, (long?)startedAt), (started.Progress.State.Status, started.Progress.State.StartedAt));
        Assert.Equal((0, startedAt), (started.Progress.Positions[0].ResourceIndex, started.Progress.Positions[0].ReadAt));
    }

    [Fact]
    public void QueuedChanges_WithATimeThatDoesntAddUp_AreRefused_WithoutSavingOrHinting()
    {
        ImportedIds book = AddEpub("a.epub");
        DeviceTime bad = new DeviceTime { At = _time.NowMs };

        Assert.Equal(ProgressStatus.InvalidTime, _service.SavePosition(book.BookId, book.EditionId, _alice, _phone,
            Queued(Edit(book.FileId, 1, 0.5), _time.NowMs + 1, _time.NowMs)).Status);
        Assert.Equal(ProgressStatus.InvalidTime, _service.SetStatus(book.BookId, _alice, ReadingStatus.Finished, bad).Status);
        Assert.Equal(ProgressStatus.InvalidTime, _service.StartOver(book.BookId, _alice, _phone, null, bad).Status);
        Assert.Null(_service.GetProgress(book.BookId, _alice).State);
        Assert.Empty(_hints.Progress);
    }

    private static PositionEdit Queued(PositionEdit edit, long at, long sentAt)
    {
        edit.Time = new DeviceTime { At = at, SentAt = sentAt };
        return edit;
    }

    private ProgressStatus SaveWith(ImportedIds ids, Action<PositionEdit> change)
    {
        PositionEdit edit = Edit(ids.FileId);
        change(edit);
        return _service.SavePosition(ids.BookId, ids.EditionId, _alice, _phone, edit).Status;
    }

    private ProgressResult Save(ImportedIds ids, int index, double progression)
    {
        ProgressResult result = _service.SavePosition(ids.BookId, ids.EditionId, _alice, _phone, Edit(ids.FileId, index, progression));
        Assert.Equal(ProgressStatus.Success, result.Status);
        return result;
    }

    private static PositionEdit Edit(long fileId, int index = 0, double progression = 0, AnchorKind? kind = AnchorKind.None, string anchor = null)
    {
        return new PositionEdit { FileId = fileId, ResourceIndex = index, Progression = progression, AnchorKind = kind, Anchor = anchor };
    }

    // An EPUB with resources of 100 and 200 bytes.
    // A MOBI's KOReader place is only a share of the file: laid
    // over its sections by size, or the start before the web reader has reported them.
    [Theory]
    [InlineData(0.0, 0, 0.0)]
    [InlineData(0.05, 0, 0.5)]
    [InlineData(0.1, 1, 0.0)]
    [InlineData(0.55, 1, 0.5)]
    [InlineData(1.0, 1, 1.0)]
    [InlineData(1.5, 1, 1.0)]
    public void Spread_LaysAShareOverTheSections(double share, int index, double progression)
    {
        ProgressFileData file = new ProgressFileData { Format = FileFormat.Mobi, ResourceSizes = { 100, 900 } };

        Assert.Equal((index, progression), ProgressService.Spread(file, share));
        Assert.Equal((0, 0.0), ProgressService.Spread(new ProgressFileData { Format = FileFormat.Mobi }, 0.7));
    }

    private ImportedIds AddEpub(string path)
    {
        return new ImportRepository(_db.ConnectionManager).Import(ImportRepositoryTests.NewBook(_library, path, "A", "S"));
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

    private ImportedIds AddEdition(long bookId, string path, string name)
    {
        ImportData data = new ImportData
        {
            Format = FileFormat.Epub,
            ExistingBookId = bookId,
            StoredFile = new StoredFileData { LibraryId = _library, RelativePath = path, Sha256 = path, KoreaderMd5 = "m", SizeBytes = 1, ModifiedAt = 1 },
            Edition = new EditionData { Name = name, LookupState = LookupState.NoIsbn },
        };
        data.Resources.Add(new StoredFileResourceData { ResourceIndex = 0, SizeBytes = 50 });
        data.Resources.Add(new StoredFileResourceData { ResourceIndex = 1, SizeBytes = 50 });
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
