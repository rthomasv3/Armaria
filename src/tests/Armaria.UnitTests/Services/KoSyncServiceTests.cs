using System;
using System.IO;
using Armaria.Server.Formats.Epub;
using Armaria.Server.Formats.Models;
using Armaria.Server.DataAccess;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services;
using Armaria.Server.Services.Models;
using Armaria.UnitTests.DataAccess;
using Armaria.UnitTests.Fakes;
using Xunit;

namespace Armaria.UnitTests.Services;

public sealed class KoSyncServiceTests : IDisposable
{
    private const string Pointer = "/body/DocFragment[2]/body/p[3]/text().5";

    private readonly InMemoryDatabase _db = new InMemoryDatabase();
    private readonly FakeLiveHints _hints = new FakeLiveHints();
    private readonly FakeTimeProvider _time = new FakeTimeProvider();
    private readonly FakeFileSystem _files = new FakeFileSystem();
    private readonly ProgressService _progress;
    private readonly KoSyncService _service;
    private readonly long _library;
    private readonly UserData _alice;
    private readonly UserData _bob;
    private readonly DeviceData _kobo;
    private readonly DeviceData _phone;
    private readonly DeviceData _bobsKobo;

    public KoSyncServiceTests()
    {
        _library = ImportRepositoryTests.AddLibrary(_db);
        KoSyncRepository koSync = new KoSyncRepository(_db.ConnectionManager);
        KoReaderConverter converter = new KoReaderConverter(koSync, _files);
        _progress = new ProgressService(new ProgressRepository(_db.ConnectionManager), new BookRepository(_db.ConnectionManager), _time, _hints, converter);
        _service = new KoSyncService(koSync, _progress, new ProgressRepository(_db.ConnectionManager), converter, _time);
        UserRepository users = new UserRepository(_db.ConnectionManager);
        _alice = new UserData { Username = "alice", PasswordHash = "h", Role = UserRole.User };
        _alice.Id = users.Add(_alice);
        _bob = new UserData { Username = "bob", PasswordHash = "h", Role = UserRole.User };
        _bob.Id = users.Add(_bob);
        DeviceRepository devices = new DeviceRepository(_db.ConnectionManager);
        _kobo = new DeviceData { UserId = _alice.Id, Name = "Kobo", Type = DeviceType.EReader, PasswordHash = "x" };
        _kobo.Id = devices.Add(_kobo);
        _phone = new DeviceData { UserId = _alice.Id, Name = "Phone", Type = DeviceType.App, InstallId = "phone" };
        _phone.Id = devices.Add(_phone);
        _bobsKobo = new DeviceData { UserId = _bob.Id, Name = "Bob's Kobo", Type = DeviceType.EReader, PasswordHash = "x" };
        _bobsKobo.Id = devices.Add(_bobsKobo);
    }

    public void Dispose()
    {
        _db.Dispose();
    }

    [Fact]
    public void Push_KeepsTheStringAtItsChapter_AsTheEReader_StampedNow()
    {
        ImportedIds book = Add("a.epub", "aaaa", FileFormat.Epub, 100, 300);

        long timestamp = _service.Push(_alice, _kobo, PushOf("aaaa", Pointer));

        PositionData place = Assert.Single(new ProgressRepository(_db.ConnectionManager).Get(book.BookId, _alice.Id).Positions);
        Assert.Equal(_time.NowMs / 1000, timestamp);
        Assert.Equal((book.FileId, 1, AnchorKind.KoReaderXPointer, Pointer), (place.FileId, place.ResourceIndex, place.AnchorKind, place.Anchor));
        // The file isn't on disk here, so the app gets the chapter with no anchor.
        PositionData app = Assert.Single(_progress.GetProgress(book.BookId, _alice).Positions);
        Assert.Equal((1, AnchorKind.None, (string)null), (app.ResourceIndex, app.AnchorKind, app.Anchor));
        Assert.Equal(("Kobo", _time.NowMs), (place.DeviceName, place.ReadAt));
        Assert.Equal(0.25, place.TotalProgression);
        Assert.Equal(ReadingStatus.InProgress, _progress.GetProgress(book.BookId, _alice).State.Status);
        Assert.Equal(new[] { (_alice.Id, book.BookId) }, _hints.Progress);
    }

    [Fact]
    public void Push_MatchesWhateverTheCaseOfTheDocument()
    {
        ImportedIds book = Add("a.epub", "7f3e9b2a6c1d4f8e0a5b3c9d2e6f1a84", FileFormat.Epub, 100, 300);

        _service.Push(_alice, _kobo, PushOf("7F3E9B2A6C1D4F8E0A5B3C9D2E6F1A84", Pointer));

        Assert.Single(_progress.GetProgress(book.BookId, _alice).Positions);
    }

    // KOReader retries anything but success for weeks, so these all "work" and change nothing.
    [Fact]
    public void Push_UnknownOrUnfitting_ChangesNothing()
    {
        ImportedIds book = Add("a.epub", "aaaa", FileFormat.Epub, 100, 300);

        Assert.Equal(_time.NowMs / 1000, _service.Push(_alice, _kobo, PushOf("ffff", Pointer)));
        _service.Push(_alice, _kobo, PushOf("aaaa", "/body/DocFragment[3].0"));
        _service.Push(_alice, _kobo, PushOf("aaaa", "12"));

        Assert.Empty(_progress.GetProgress(book.BookId, _alice).Positions);
        Assert.Empty(_hints.Progress);
    }

    // KOReader pushes on every sleep and close, read or not.
    [Fact]
    public void Push_TheSameStringAgain_IsNoReading()
    {
        ImportedIds book = Add("a.epub", "aaaa", FileFormat.Epub, 100, 300);
        _service.Push(_alice, _kobo, PushOf("aaaa", Pointer));
        long first = _time.NowMs;
        _time.Advance(TimeSpan.FromMinutes(5));
        Phone(book, 0);
        _time.Advance(TimeSpan.FromMinutes(5));

        // The Kobo wakes still open at its old place and pushes it again.
        _service.Push(_alice, _kobo, PushOf("aaaa", Pointer));

        PositionData place = Assert.Single(_progress.GetProgress(book.BookId, _alice).Positions);
        Assert.Equal("Phone", place.DeviceName);
        Assert.NotEqual(first, place.ReadAt);

        // Real reading moves it again.
        _service.Push(_alice, _kobo, PushOf("aaaa", "/body/DocFragment[2]/body/p[9]"));
        Assert.Equal("Kobo", Assert.Single(_progress.GetProgress(book.BookId, _alice).Positions).DeviceName);
    }

    // Accepting a pulled place makes KOReader push it straight back: an echo, not reading.
    [Fact]
    public void Pull_SendsTheWebReadersChapterStart_AndItsEchoIsNoReading()
    {
        ImportedIds book = Add("a.epub", "aaaa", FileFormat.Epub, 100, 300);
        Phone(book, 1, 0.5, "epubcfi(/6/4!/4/2/1:0)");
        long readAt = _time.NowMs;
        _time.Advance(TimeSpan.FromMinutes(3));

        KoSyncPosition pulled = _service.Pull(_alice, _kobo, "aaaa");
        _time.Advance(TimeSpan.FromMinutes(3));
        _service.Push(_alice, _kobo, PushOf("aaaa", pulled.Progress));

        Assert.Equal("/body/DocFragment[2].0", pulled.Progress);
        Assert.Equal(("Phone", $"armaria-{_phone.Id}", readAt / 1000), (pulled.Device, pulled.DeviceId, pulled.Timestamp));
        Assert.Equal(0.625, pulled.Percentage);
        PositionData place = Assert.Single(_progress.GetProgress(book.BookId, _alice).Positions);
        Assert.Equal(("Phone", readAt), (place.DeviceName, place.ReadAt));
    }

    // Its own place comes back with its own model and id, so KOReader knows it and leaves it
    // alone; another e-reader sees the name the user gave the one that read it.
    // The converter at work on a real EPUB (the KOReader pointer test book): a KOReader
    // pointer is placed in its chapter by its text, reaches the app as a CFI, and the web
    // reader's CFI reaches KOReader as the exact character.
    [Fact]
    public void Epub_PointersAndCfisConvertBothWays()
    {
        ImportedIds book = AddTestBook();
        const string pointer = "/body/DocFragment[3]/body/p[1]/text()[2].14";

        _service.Push(_alice, _kobo, PushOf("tttt", pointer));

        PositionData stored = Assert.Single(new ProgressRepository(_db.ConnectionManager).Get(book.BookId, _alice.Id).Positions);
        Assert.Equal((2, AnchorKind.KoReaderXPointer, pointer), (stored.ResourceIndex, stored.AnchorKind, stored.Anchor));
        Assert.InRange(stored.Progression, 0.1, 0.4);
        PositionData app = Assert.Single(_progress.GetProgress(book.BookId, _alice).Positions);
        Assert.Equal(AnchorKind.Cfi, app.AnchorKind);
        Assert.StartsWith("epubcfi(/6/6!/4/", app.Anchor);

        // The phone reads on from that CFI's spot; the Kobo pulls it back exactly.
        _time.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(ProgressStatus.Success, _progress.SavePosition(book.BookId, book.EditionId, _alice, _phone, new PositionEdit
        {
            FileId = book.FileId, ResourceIndex = 2, Progression = 0.3, AnchorKind = AnchorKind.Cfi, Anchor = app.Anchor,
        }).Status);
        Assert.Equal(pointer, _service.Pull(_alice, _kobo, "tttt").Progress);
    }

    [Fact]
    public void Pull_KOReadersOwnString_ComesBackAsItIs_MarkedAsItsOwn()
    {
        ImportedIds book = Add("a.epub", "aaaa", FileFormat.Epub, 100, 300);
        DeviceData clara = new DeviceData { UserId = _alice.Id, Name = "Clara", Type = DeviceType.EReader, PasswordHash = "x" };
        clara.Id = new DeviceRepository(_db.ConnectionManager).Add(clara);
        _service.Push(_alice, _kobo, PushOf("aaaa", Pointer));

        KoSyncPosition own = _service.Pull(_alice, _kobo, "aaaa");
        KoSyncPosition other = _service.Pull(_alice, clara, "aaaa");

        Assert.Equal((Pointer, "Kobo_storm", "EF4D"), (own.Progress, own.Device, own.DeviceId));
        Assert.Equal((Pointer, "Kobo", $"armaria-{_kobo.Id}"), (other.Progress, other.Device, other.DeviceId));
    }

    // One device password in two KOReaders (a Kobo and a phone): each place carries the model
    // and id it was pushed with, so the other one never takes it for its own.
    [Fact]
    public void Pull_CarriesTheIdentityItWasPushedWith()
    {
        ImportedIds first = Add("a.epub", "aaaa", FileFormat.Epub, 100, 300);
        ImportedIds second = Add("b.epub", "bbbb", FileFormat.Epub, 100, 300);
        _service.Push(_alice, _kobo, PushOf("aaaa", Pointer));
        KoSyncPush fromPhone = PushOf("bbbb", Pointer);
        fromPhone.Device = "Android";
        fromPhone.DeviceId = "PHONE1";
        _service.Push(_alice, _kobo, fromPhone);

        Assert.Equal(("Kobo_storm", "EF4D"), (_service.Pull(_alice, _kobo, "aaaa").Device, _service.Pull(_alice, _kobo, "aaaa").DeviceId));
        Assert.Equal(("Android", "PHONE1"), (_service.Pull(_alice, _kobo, "bbbb").Device, _service.Pull(_alice, _kobo, "bbbb").DeviceId));
    }

    [Fact]
    public void Pull_NothingToSend_IsNull()
    {
        ImportedIds book = Add("a.epub", "aaaa", FileFormat.Epub, 100, 300);
        long azw3 = AddFile(book, "a.azw3", "cccc", FileFormat.Azw3);
        ImportedIds mobi = Add("m.mobi", "mmmm", FileFormat.Mobi);

        Assert.Null(_service.Pull(_alice, _kobo, "aaaa"));
        Assert.Null(_service.Pull(_alice, _kobo, "ffff"));
        // Read in another file of the edition, or a MOBI in the web reader.
        Assert.True(_progress.SavePosition(book.BookId, book.EditionId, _alice, _phone, new PositionEdit
        {
            FileId = azw3, ResourceIndex = 0, Progression = 0, AnchorKind = AnchorKind.None,
        }).Status == ProgressStatus.Success);
        Assert.Null(_service.Pull(_alice, _kobo, "aaaa"));
        _progress.SavePosition(mobi.BookId, mobi.EditionId, _alice, _phone, new PositionEdit
        {
            FileId = mobi.FileId, ResourceIndex = 0, Progression = 0.2, AnchorKind = AnchorKind.Cfi, Anchor = "epubcfi(/6/2!)",
        });
        Assert.Null(_service.Pull(_alice, _kobo, "mmmm"));
        // Someone else's reading never reaches them.
        Assert.Null(_service.Pull(_bob, _bobsKobo, "aaaa"));
    }

    [Fact]
    public void Push_Pages_AndTheLastPageFinishes()
    {
        ImportedIds comic = Add("c.cbz", "cccc", FileFormat.Cbz, 1, 1, 1, 1);

        _service.Push(_alice, _kobo, PushOf("cccc", "3"));
        PositionData place = Assert.Single(_progress.GetProgress(comic.BookId, _alice).Positions);
        Assert.Equal((2, AnchorKind.None, (string)null), (place.ResourceIndex, place.AnchorKind, place.Anchor));
        Assert.Equal("3", _service.Pull(_alice, _kobo, "cccc").Progress);

        _service.Push(_alice, _kobo, PushOf("cccc", "4"));
        Assert.Equal(ReadingStatus.Finished, _progress.GetProgress(comic.BookId, _alice).State.Status);
    }

    // An EPUB in a Comics library: KOReader opens it as an EPUB, each page a chapter of its
    // own, so its chapter is our page.
    [Fact]
    public void AComicEpub_AChapterIsAPage_BothWays_AndTheLastPageFinishes()
    {
        long comics = new LibraryRepository(_db.ConnectionManager).Add(new LibraryData { Name = "Comics", RootPath = "/c", Type = LibraryType.Comics });
        ImportData data = ImportRepositoryTests.NewBook(comics, "Harbor/Harbor v01.epub", "A", "S");
        data.StoredFile.KoreaderMd5 = "eeee";
        data.Resources.Clear();
        for (int i = 0; i < 4; i++)
        {
            data.Resources.Add(new StoredFileResourceData { ResourceIndex = i, SizeBytes = 1, EntryName = $"i-{i}.jpg", Width = 985, Height = 1400 });
        }
        ImportedIds comic = new ImportRepository(_db.ConnectionManager).Import(data);
        const string third = "/body/DocFragment[3]/body/svg.0";

        _service.Push(_alice, _kobo, PushOf("eeee", third));
        PositionData place = Assert.Single(_progress.GetProgress(comic.BookId, _alice).Positions);
        Assert.Equal((2, 0d, AnchorKind.None, (string)null), (place.ResourceIndex, place.Progression, place.AnchorKind, place.Anchor));
        Assert.Equal(0.75, place.TotalProgression);
        Assert.Equal(third, _service.Pull(_alice, _kobo, "eeee").Progress);
        Assert.Equal(ReadingStatus.InProgress, _progress.GetProgress(comic.BookId, _alice).State.Status);

        // Read on in the app, by page: KOReader gets that page's chapter.
        _time.Advance(TimeSpan.FromMinutes(1));
        Phone(comic, 1);
        Assert.Equal("/body/DocFragment[2].0", _service.Pull(_alice, _kobo, "eeee").Progress);

        _time.Advance(TimeSpan.FromMinutes(1));
        _service.Push(_alice, _kobo, PushOf("eeee", "/body/DocFragment[4]/body/svg.0"));
        Assert.Equal(ReadingStatus.Finished, _progress.GetProgress(comic.BookId, _alice).State.Status);
    }

    // Finished in KOReader, with or without a place synced first.
    [Fact]
    public void SetStatus_Complete_FinishesTheBook_KeepingItsPlace()
    {
        ImportedIds synced = Add("a.epub", "aaaa", FileFormat.Epub, 100, 300);
        ImportedIds unsynced = Add("b.epub", "bbbb", FileFormat.Epub, 100, 300);
        _service.Push(_alice, _kobo, PushOf("aaaa", Pointer));
        _time.Advance(TimeSpan.FromMinutes(5));

        Assert.Equal(_time.NowMs / 1000, _service.SetStatus(_alice, _kobo, "AAAA", "complete"));
        _service.SetStatus(_alice, _kobo, "bbbb", "complete");

        BookProgressData read = _progress.GetProgress(synced.BookId, _alice);
        Assert.Equal(ReadingStatus.Finished, read.State.Status);
        Assert.Equal(Pointer, Assert.Single(new ProgressRepository(_db.ConnectionManager).Get(synced.BookId, _alice.Id).Positions).Anchor);
        BookProgressData neverSynced = _progress.GetProgress(unsynced.BookId, _alice);
        Assert.Equal(ReadingStatus.Finished, neverSynced.State.Status);
        Assert.Empty(neverSynced.Positions);
        Assert.Contains((_alice.Id, unsynced.BookId), _hints.Progress);

        // Pushes after that (on close and sleep) keep it finished.
        _service.Push(_alice, _kobo, PushOf("aaaa", "/body/DocFragment[2]/body/p[9]"));
        Assert.Equal(ReadingStatus.Finished, _progress.GetProgress(synced.BookId, _alice).State.Status);
    }

    // Reset in KOReader: the book is unread again, and re-reading to the very place it was at
    // counts as reading rather than as the e-reader's old string pushed again.
    [Fact]
    public void SetStatus_New_MakesItUnread_AndForgetsTheLastString()
    {
        ImportedIds book = Add("a.epub", "aaaa", FileFormat.Epub, 100, 300);
        _service.Push(_alice, _kobo, PushOf("aaaa", Pointer));
        _time.Advance(TimeSpan.FromMinutes(5));

        _service.SetStatus(_alice, _kobo, "aaaa", "new");

        BookProgressData reset = _progress.GetProgress(book.BookId, _alice);
        Assert.Equal(ReadingStatus.Unread, reset.State.Status);
        Assert.Empty(reset.Positions);
        Assert.Null(_service.Pull(_alice, _kobo, "aaaa"));

        _time.Advance(TimeSpan.FromMinutes(5));
        _service.Push(_alice, _kobo, PushOf("aaaa", Pointer));
        Assert.Equal(ReadingStatus.InProgress, _progress.GetProgress(book.BookId, _alice).State.Status);
    }

    // Mark as reading on a finished book: in progress again at the place it has, keeping when
    // it was started; with no place, unread ("in progress" always has a place). The next
    // push makes that one in progress as usual.
    [Fact]
    public void SetStatus_Reading_UnfinishesAFinishedBook()
    {
        ImportedIds read = Add("a.epub", "aaaa", FileFormat.Epub, 100, 300);
        ImportedIds unread = Add("b.epub", "bbbb", FileFormat.Epub, 100, 300);
        _service.Push(_alice, _kobo, PushOf("aaaa", Pointer));
        long started = _time.NowMs;
        _time.Advance(TimeSpan.FromMinutes(5));
        _service.SetStatus(_alice, _kobo, "aaaa", "complete");
        _service.SetStatus(_alice, _kobo, "bbbb", "complete");
        _time.Advance(TimeSpan.FromMinutes(5));

        _service.SetStatus(_alice, _kobo, "aaaa", "reading");
        _service.SetStatus(_alice, _kobo, "bbbb", "reading");

        BookProgressData back = _progress.GetProgress(read.BookId, _alice);
        Assert.Equal((ReadingStatus.InProgress, (long?)started), (back.State.Status, back.State.StartedAt));
        Assert.Equal(Pointer, Assert.Single(new ProgressRepository(_db.ConnectionManager).Get(read.BookId, _alice.Id).Positions).Anchor);
        Assert.Equal(ReadingStatus.Unread, _progress.GetProgress(unread.BookId, _alice).State.Status);

        _time.Advance(TimeSpan.FromMinutes(5));
        _service.Push(_alice, _kobo, PushOf("bbbb", Pointer));
        Assert.Equal(ReadingStatus.InProgress, _progress.GetProgress(unread.BookId, _alice).State.Status);
    }

    // "reading" only un-finishes; On hold changes nothing for now; nor does a status for a
    // book the user has no file for. All answer as if saved, so the plugin's queue doesn't
    // keep them.
    [Fact]
    public void SetStatus_OtherStatusesAndUnknownBooks_ChangeNothing()
    {
        ImportedIds book = Add("a.epub", "aaaa", FileFormat.Epub, 100, 300);
        ImportedIds reading = Add("c.epub", "cccc", FileFormat.Epub, 100, 300);
        ImportedIds untouched = Add("b.epub", "bbbb", FileFormat.Epub, 100);
        _service.SetStatus(_alice, _kobo, "aaaa", "complete");
        _service.Push(_alice, _kobo, PushOf("cccc", Pointer));
        _hints.Progress.Clear();

        _service.SetStatus(_alice, _kobo, "cccc", "reading");
        _service.SetStatus(_alice, _kobo, "bbbb", "reading");
        _service.SetStatus(_alice, _kobo, "aaaa", "abandoned");
        Assert.Equal(_time.NowMs / 1000, _service.SetStatus(_alice, _kobo, "ffff", "complete"));

        Assert.Equal(ReadingStatus.Finished, _progress.GetProgress(book.BookId, _alice).State.Status);
        Assert.Equal(ReadingStatus.InProgress, _progress.GetProgress(reading.BookId, _alice).State.Status);
        Assert.Null(_progress.GetProgress(untouched.BookId, _alice).State);
        Assert.Empty(_hints.Progress);
    }

    // The same bytes in two editions (a second copy of the file): the one the user read
    // most recently.
    [Fact]
    public void Push_SameBytesInTwoEditions_GoesToTheOneReadLast()
    {
        ImportedIds first = Add("a.epub", "aaaa", FileFormat.Epub, 100, 300);
        ImportedIds copy = Add("copy/a.epub", "aaaa", FileFormat.Epub, 100, 300);

        Phone(copy, 0);
        _service.Push(_alice, _kobo, PushOf("aaaa", Pointer));
        Assert.Equal("Kobo", Assert.Single(_progress.GetProgress(copy.BookId, _alice).Positions).DeviceName);
        Assert.Empty(_progress.GetProgress(first.BookId, _alice).Positions);
    }

    // pointer-test.epub (Positions/Fixtures) as a scanned book on the fake disk.
    private ImportedIds AddTestBook()
    {
        byte[] bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Positions", "Fixtures", "pointer-test.epub"));
        _files.Files["/b/pointer-test.epub"] = bytes;
        ImportData data = ImportRepositoryTests.NewBook(_library, "pointer-test.epub", "A", "S");
        data.StoredFile.KoreaderMd5 = "tttt";
        data.Resources.Clear();
        using (MemoryStream stream = new MemoryStream(bytes))
        {
            foreach (ResourceInfo resource in EpubReader.Read(stream).Resources)
            {
                data.Resources.Add(new StoredFileResourceData { ResourceIndex = resource.Index, SizeBytes = resource.SizeBytes, EntryName = resource.EntryName });
            }
        }
        return new ImportRepository(_db.ConnectionManager).Import(data);
    }

    private static KoSyncPush PushOf(string document, string progress)
    {
        return new KoSyncPush { Document = document, Progress = progress, Percentage = 0.5, Device = "Kobo_storm", DeviceId = "EF4D" };
    }

    private void Phone(ImportedIds book, int resourceIndex, double progression = 0, string cfi = null)
    {
        ProgressResult saved = _progress.SavePosition(book.BookId, book.EditionId, _alice, _phone, new PositionEdit
        {
            FileId = book.FileId, ResourceIndex = resourceIndex, Progression = progression,
            AnchorKind = cfi == null ? AnchorKind.None : AnchorKind.Cfi, Anchor = cfi,
        });
        Assert.Equal(ProgressStatus.Success, saved.Status);
    }

    private ImportedIds Add(string path, string md5, FileFormat format, params long[] sizes)
    {
        ImportData data = ImportRepositoryTests.NewBook(_library, path, "A", "S");
        data.Format = format;
        data.StoredFile.KoreaderMd5 = md5;
        data.Resources.Clear();
        for (int i = 0; i < sizes.Length; i++)
        {
            data.Resources.Add(new StoredFileResourceData { ResourceIndex = i, SizeBytes = sizes[i] });
        }
        return new ImportRepository(_db.ConnectionManager).Import(data);
    }

    private long AddFile(ImportedIds ids, string path, string md5, FileFormat format)
    {
        return new ImportRepository(_db.ConnectionManager).Import(new ImportData
        {
            Format = format,
            ExistingBookId = ids.BookId,
            ExistingEditionId = ids.EditionId,
            StoredFile = new StoredFileData { LibraryId = _library, RelativePath = path, Sha256 = path, KoreaderMd5 = md5, SizeBytes = 1, ModifiedAt = 1 },
        }).FileId;
    }
}
