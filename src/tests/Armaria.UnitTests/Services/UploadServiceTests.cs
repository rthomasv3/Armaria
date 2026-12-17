using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services;
using Armaria.Server.Services.Models;
using Armaria.Server.Storage;
using Armaria.UnitTests.Fakes;
using Xunit;

namespace Armaria.UnitTests.Services;

public sealed class UploadServiceTests
{
    private const string Root = "/library/Books";
    private const string Staging = Root + "/.armaria-uploads";
    private const long Day = 24L * 60 * 60 * 1000;

    private readonly FakeLibraryRepository _libraries = new FakeLibraryRepository();
    private readonly FakeFileSystem _files = new FakeFileSystem();
    private readonly FakeLogService _log = new FakeLogService();
    private readonly FakeTimeProvider _time = new FakeTimeProvider();
    private readonly UploadService _service;
    private readonly UserData _ada = new UserData { Id = 1, Username = "ada" };
    private readonly UserData _bea = new UserData { Id = 2, Username = "bea" };
    private readonly long _books;
    private readonly long _comics;

    public UploadServiceTests()
    {
        _books = _libraries.Add(new LibraryData { Name = "Books", RootPath = Root, Type = LibraryType.Books });
        _comics = _libraries.Add(new LibraryData { Name = "Comics", RootPath = "/library/Comics", Type = LibraryType.Comics });
        _files.Directories.Add(Root);
        _files.Directories.Add("/library/Comics");
        _service = new UploadService(_libraries, _files, _log, _time);
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public void Check_WritesAndRemovesATestFile()
    {
        UploadCheck check = _service.Check(_ada, _books);

        Assert.True(check.Found);
        Assert.True(check.Writable);
        Assert.Empty(_files.Files);
        Assert.Empty(_log.Entries);
    }

    [Fact]
    public void Check_NoSuchLibrary_OrOneTheUserCantSee()
    {
        _libraries.Hidden.Add((_bea.Id, _books));

        Assert.False(_service.Check(_ada, 999).Found);
        Assert.False(_service.Check(_bea, _books).Found);
        // Nothing was written for the user who can't see it.
        Assert.Empty(_files.Files);
        Assert.True(_service.Check(_ada, _books).Found);
    }

    [Fact]
    public void Check_ReadOnlyFolder_SaysWhy_AndLogsIt()
    {
        _files.WriteFailure = new IOException("Read-only file system : '/library/Books/.armaria-uploads'", 30);

        UploadCheck check = _service.Check(_ada, _books);

        Assert.True(check.Found);
        Assert.False(check.Writable);
        Assert.Equal(WriteProblem.ReadOnly, check.Problem);
        Assert.Contains(_log.Entries, e => e.Message.StartsWith("Library \"Books\": can't add files to /library/Books (Read-only file system", StringComparison.Ordinal));
    }

    [Fact]
    public void Check_FolderTheServerMayNotWrite()
    {
        _files.WriteFailure = new UnauthorizedAccessException("Access to the path is denied.");

        Assert.Equal(WriteProblem.NotAllowed, _service.Check(_ada, _books).Problem);
    }

    // A share that isn't mounted mustn't get a folder made where it would be.
    [Fact]
    public void Check_MissingFolder_WritesNothing()
    {
        _files.Directories.Remove(Root);

        UploadCheck check = _service.Check(_ada, _books);

        Assert.False(check.Writable);
        Assert.Equal(WriteProblem.Missing, check.Problem);
        Assert.Empty(_files.Files);
    }

    // What a share that isn't mounted leaves is its mount point: there, and empty. With
    // files on record for the library, nothing is written to it.
    [Fact]
    public void Check_EmptyFolderOfALibraryWithFiles_WritesNothing()
    {
        _libraries.WithFiles.Add(_books);

        UploadCheck check = _service.Check(_ada, _books);

        Assert.False(check.Writable);
        Assert.Equal(WriteProblem.Empty, check.Problem);
        Assert.Empty(_files.Files);
        Assert.Contains(_log.Entries, e => e.Message.Contains("is empty, but the library has files on record"));

        // The uploads folder left by an earlier try doesn't make it look mounted.
        _files.Directories.Add(Staging);
        Assert.Equal(WriteProblem.Empty, _service.Check(_ada, _books).Problem);
        Assert.Equal(UploadStatus.NotWritable, _service.Start(_ada, 1, _books, "dune.epub", 10).Status);
        Assert.Empty(_files.Files);

        // With anything of the library's in it, it's the real folder.
        _files.WriteAllBytes(Root + "/Dune/Dune.epub", new byte[1]);
        Assert.True(_service.Check(_ada, _books).Writable);
    }

    // A new library starts with an empty folder and nothing on record: uploads fill it.
    [Fact]
    public void Check_And_Start_EmptyFolderOfANewLibrary_Work()
    {
        Assert.True(_service.Check(_ada, _books).Writable);

        UploadResult started = _service.Start(_ada, 1, _books, "dune.epub", 10);

        Assert.Equal(UploadStatus.Success, started.Status);
        // Now only the uploads folder is in it: still a new library's folder.
        Assert.True(_service.Check(_ada, _books).Writable);
    }

    [Fact]
    public void Start_MakesAnEmptyStagedFileInTheLibrary()
    {
        UploadResult result = _service.Start(_ada, 7, _books, "  Dune.epub ", 2048);

        Assert.Equal(UploadStatus.Success, result.Status);
        Assert.Equal("Dune.epub", result.Upload.FileName);
        Assert.Equal(2048, result.Upload.Size);
        Assert.Equal(0, result.Upload.Received);
        Assert.False(result.Upload.Complete);
        Assert.Matches("^[0-9a-f]{32}$", result.Upload.Id);
        Assert.Equal($"{Staging}/{result.Upload.Id}.part", result.Upload.Path);
        Assert.Empty(_files.Files[result.Upload.Path]);
        Assert.Same(result.Upload, _service.Get(_ada, result.Upload.Id));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    [InlineData("../Dune.epub")]
    [InlineData("books\\Dune.epub")]
    [InlineData(".hidden.epub")]
    [InlineData("Du\nne.epub")]
    public void Start_RefusesNamesThatArentAFilesName(string name)
    {
        UploadResult result = _service.Start(_ada, 7, _books, name, 10);

        Assert.Equal(UploadStatus.InvalidFileName, result.Status);
        Assert.Empty(_files.Files);
    }

    [Theory]
    [InlineData("Dune.epub", true, null)]
    [InlineData("Dune.AZW3", true, null)]
    [InlineData("Dune.pdf", true, null)]
    [InlineData("Akira v01.cbz", true, "Comic archives belong in a Comics library.")]
    [InlineData("Dune.txt", true, "A Books library takes EPUB, AZW3, MOBI and PDF files.")]
    [InlineData("Dune", true, "A Books library takes EPUB, AZW3, MOBI and PDF files.")]
    [InlineData("Akira v01.cbz", false, null)]
    [InlineData("Akira v01.pdf", false, null)]
    [InlineData("Akira v01.cbr", false, "CBR comics aren't supported; convert them to CBZ.")]
    [InlineData("Akira v01.epub", false, null)]
    [InlineData("Dune.mobi", false, "MOBI books belong in a Books library.")]
    [InlineData("Akira.zip", false, "A Comics library takes CBZ, EPUB and PDF files.")]
    public void Start_TakesOnlyWhatTheLibraryReads(string name, bool books, string problem)
    {
        UploadResult result = _service.Start(_ada, 7, books ? _books : _comics, name, 10);

        Assert.Equal(problem == null ? UploadStatus.Success : UploadStatus.WrongFormat, result.Status);
        Assert.Equal(problem, result.Detail);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(UploadService.MaxFileBytes + 1)]
    public void Start_RefusesEmptyAndOversizedFiles(long size)
    {
        Assert.Equal(UploadStatus.InvalidSize, _service.Start(_ada, 7, _books, "Dune.epub", size).Status);
        Assert.Equal(UploadStatus.Success, _service.Start(_ada, 7, _books, "Dune.epub", UploadService.MaxFileBytes).Status);
    }

    [Fact]
    public void AnUpload_EndsWhenItsLibraryIsTakenFromTheUser()
    {
        UploadResult started = _service.Start(_ada, 7, _books, "Dune.epub", 10);
        Assert.Single(_files.Files);

        _libraries.Hidden.Add((_ada.Id, _books));

        Assert.Null(_service.Get(_ada, started.Upload.Id));
        // Its staged file went with it, and it stays gone if the library comes back.
        Assert.Empty(_files.Files);
        _libraries.Hidden.Clear();
        Assert.Null(_service.Get(_ada, started.Upload.Id));
        Assert.False(_service.Cancel(_ada, started.Upload.Id));
    }

    [Fact]
    public void Start_NoSuchLibrary_OrOneTheUserCantSee()
    {
        _libraries.Hidden.Add((_bea.Id, _books));

        Assert.Equal(UploadStatus.NotFound, _service.Start(_ada, 7, 999, "Dune.epub", 10).Status);
        Assert.Equal(UploadStatus.NotFound, _service.Start(_bea, 8, _books, "Dune.epub", 10).Status);
        Assert.Empty(_files.Files);
    }

    [Fact]
    public void Start_FolderThatCantBeWritten_SaysWhy()
    {
        _files.WriteFailure = new IOException("No space left on device", 28);

        UploadResult result = _service.Start(_ada, 7, _books, "Dune.epub", 10);

        Assert.Equal(UploadStatus.NotWritable, result.Status);
        Assert.Equal(WriteProblem.Full, result.Problem);
        Assert.Null(result.Upload);
        Assert.Contains(_log.Entries, e => e.Message.Contains("ada's upload couldn't start in /library/Books"));
    }

    // One upload per device: starting another cancels the first. Another device's stays.
    [Fact]
    public void Start_ReplacesThisDevicesEarlierUpload()
    {
        StagedUpload first = _service.Start(_ada, 7, _books, "Dune.epub", 10).Upload;
        StagedUpload elsewhere = _service.Start(_ada, 8, _books, "Emma.epub", 10).Upload;

        StagedUpload second = _service.Start(_ada, 7, _comics, "Akira v01.cbz", 10).Upload;

        Assert.Null(_service.Get(_ada, first.Id));
        Assert.False(_files.FileExists(first.Path));
        Assert.NotNull(_service.Get(_ada, elsewhere.Id));
        Assert.NotNull(_service.Get(_ada, second.Id));
        Assert.Equal($"/library/Comics/.armaria-uploads/{second.Id}.part", second.Path);
    }

    [Fact]
    public async Task Append_PiecesArriveInOrder_UntilTheFileIsWhole()
    {
        StagedUpload upload = _service.Start(_ada, 7, _books, "Dune.epub", 5).Upload;

        UploadResult first = await _service.Append(_ada, upload.Id, 0, Bytes(1, 2, 3), Cancel);
        Assert.Equal(UploadStatus.Success, first.Status);
        Assert.Equal(3, first.Upload.Received);
        Assert.False(first.Upload.Complete);

        UploadResult second = await _service.Append(_ada, upload.Id, 3, Bytes(4, 5), Cancel);
        Assert.Equal(5, second.Upload.Received);
        Assert.True(second.Upload.Complete);
        Assert.Equal(new byte[] { 1, 2, 3, 4, 5 }, _files.Files[upload.Path]);
    }

    // The answer to a piece was lost and it's sent again: nothing is written twice.
    [Fact]
    public async Task Append_APieceSentAgain_ChangesNothing()
    {
        StagedUpload upload = _service.Start(_ada, 7, _books, "Dune.epub", 5).Upload;
        await _service.Append(_ada, upload.Id, 0, Bytes(1, 2, 3), Cancel);

        UploadResult again = await _service.Append(_ada, upload.Id, 0, Bytes(1, 2, 3), Cancel);

        Assert.Equal(UploadStatus.Success, again.Status);
        Assert.Equal(3, again.Upload.Received);
        Assert.Equal(new byte[] { 1, 2, 3 }, _files.Files[upload.Path]);
    }

    [Fact]
    public async Task Append_APieceThatSkipsAhead_IsRefused()
    {
        StagedUpload upload = _service.Start(_ada, 7, _books, "Dune.epub", 5).Upload;

        UploadResult result = await _service.Append(_ada, upload.Id, 2, Bytes(3, 4), Cancel);

        Assert.Equal(UploadStatus.WrongOffset, result.Status);
        Assert.Equal(0, result.Upload.Received);
        Assert.Empty(_files.Files[upload.Path]);
    }

    [Fact]
    public async Task Append_PastTheFilesSize_IsRefused_AndWritesNothing()
    {
        StagedUpload upload = _service.Start(_ada, 7, _books, "Dune.epub", 4).Upload;
        await _service.Append(_ada, upload.Id, 0, Bytes(1, 2, 3), Cancel);

        UploadResult result = await _service.Append(_ada, upload.Id, 3, Bytes(4, 5), Cancel);

        Assert.Equal(UploadStatus.PieceTooLarge, result.Status);
        Assert.Equal(new byte[] { 1, 2, 3 }, _files.Files[upload.Path]);
    }

    [Fact]
    public async Task Append_APieceOverThePieceSize_IsRefused()
    {
        StagedUpload upload = _service.Start(_ada, 7, _books, "Dune.epub", UploadService.MaxFileBytes).Upload;

        UploadResult whole = await _service.Append(_ada, upload.Id, 0, new MemoryStream(new byte[UploadService.PieceBytes]), Cancel);
        UploadResult over = await _service.Append(_ada, upload.Id, UploadService.PieceBytes, new MemoryStream(new byte[UploadService.PieceBytes + 1]), Cancel);

        Assert.Equal(UploadStatus.Success, whole.Status);
        Assert.Equal(UploadStatus.PieceTooLarge, over.Status);
        Assert.Equal(UploadService.PieceBytes, _files.Files[upload.Path].Length);
    }

    [Fact]
    public async Task Append_AWriteThatFails_EndsTheUpload()
    {
        StagedUpload upload = _service.Start(_ada, 7, _books, "Dune.epub", 5).Upload;
        _files.WriteFailure = new IOException("No space left on device", 28);

        UploadResult result = await _service.Append(_ada, upload.Id, 0, Bytes(1, 2, 3), Cancel);

        Assert.Equal(UploadStatus.NotWritable, result.Status);
        Assert.Equal(WriteProblem.Full, result.Problem);
        Assert.Null(_service.Get(_ada, upload.Id));
        Assert.False(_files.FileExists(upload.Path));
        Assert.Contains(_log.Entries, e => e.Message.StartsWith("ada's upload of \"Dune.epub\" stopped", StringComparison.Ordinal));
    }

    // Someone deleted the staged file on the share, or it isn't the size that was written.
    [Fact]
    public async Task Append_StagedFileGoneOrChanged_EndsTheUpload()
    {
        StagedUpload upload = _service.Start(_ada, 7, _books, "Dune.epub", 5).Upload;
        await _service.Append(_ada, upload.Id, 0, Bytes(1, 2), Cancel);
        _files.Files[upload.Path] = new byte[1];

        UploadResult result = await _service.Append(_ada, upload.Id, 2, Bytes(3), Cancel);

        Assert.Equal(UploadStatus.NotFound, result.Status);
        Assert.Null(_service.Get(_ada, upload.Id));
        Assert.False(_files.FileExists(upload.Path));
    }

    [Fact]
    public async Task AnUpload_IsOnlyItsOwnUsers()
    {
        StagedUpload upload = _service.Start(_ada, 7, _books, "Dune.epub", 5).Upload;

        Assert.Null(_service.Get(_bea, upload.Id));
        Assert.Equal(UploadStatus.NotFound, (await _service.Append(_bea, upload.Id, 0, Bytes(1), Cancel)).Status);
        Assert.False(_service.Cancel(_bea, upload.Id));
        Assert.Null(_service.Get(_ada, "not-an-id"));
        Assert.Null(_service.Get(_ada, null));

        Assert.NotNull(_service.Get(_ada, upload.Id));
        Assert.Empty(_files.Files[upload.Path]);
    }

    [Fact]
    public async Task Cancel_DeletesTheStagedFile()
    {
        StagedUpload upload = _service.Start(_ada, 7, _books, "Dune.epub", 5).Upload;
        await _service.Append(_ada, upload.Id, 0, Bytes(1, 2), Cancel);

        Assert.True(_service.Cancel(_ada, upload.Id));

        Assert.Empty(_files.Files);
        Assert.Null(_service.Get(_ada, upload.Id));
        Assert.False(_service.Cancel(_ada, upload.Id));
        Assert.Equal(UploadStatus.NotFound, (await _service.Append(_ada, upload.Id, 2, Bytes(3), Cancel)).Status);
    }

    [Fact]
    public async Task Sweep_RemovesUploadsIdleForADay_AndKeepsTheRest()
    {
        StagedUpload idle = _service.Start(_ada, 7, _books, "Dune.epub", 5).Upload;
        _time.Advance(TimeSpan.FromHours(23));
        StagedUpload going = _service.Start(_bea, 9, _books, "Emma.epub", 5).Upload;
        // A piece arriving restarts an upload's day.
        StagedUpload slow = _service.Start(_ada, 8, _books, "Ulysses.epub", 5).Upload;
        _time.Advance(TimeSpan.FromHours(2));
        await _service.Append(_ada, slow.Id, 0, Bytes(1), Cancel);
        _time.Advance(TimeSpan.FromHours(23));
        await _service.Append(_bea, going.Id, 0, Bytes(1), Cancel);

        _service.Sweep(_libraries.Get(_books));

        Assert.Null(_service.Get(_ada, idle.Id));
        Assert.False(_files.FileExists(idle.Path));
        Assert.NotNull(_service.Get(_ada, slow.Id));
        Assert.NotNull(_service.Get(_bea, going.Id));
        Assert.Equal(new[] { going.Path, slow.Path }.OrderBy(p => p), _files.Files.Keys.OrderBy(p => p));
        Assert.Contains(_log.Entries, e => e.Message == "Library \"Books\": removed 1 unfinished upload(s) left for a day");
    }

    // After a restart nothing is remembered: the files' own dates decide.
    [Fact]
    public void Sweep_RemovesWhateverElseHasBeenThereForADay()
    {
        _files.WriteAllBytes($"{Staging}/0123.part", new byte[9]);
        _files.ModifiedTimes[$"{Staging}/0123.part"] = _time.NowMs - Day - 1000;
        _files.WriteAllBytes($"{Staging}/check-abcd.tmp", new byte[0]);
        _files.ModifiedTimes[$"{Staging}/check-abcd.tmp"] = _time.NowMs - 3 * Day;
        _files.WriteAllBytes($"{Staging}/4567.part", new byte[9]);
        _files.ModifiedTimes[$"{Staging}/4567.part"] = _time.NowMs - Day + 60000;
        _files.WriteAllBytes(Root + "/Dune/Dune.epub", new byte[9]);

        _service.Sweep(_libraries.Get(_books));

        Assert.Equal(new[] { $"{Staging}/4567.part", Root + "/Dune/Dune.epub" }.OrderBy(p => p), _files.Files.Keys.OrderBy(p => p));
    }

    // The staged file's date is the share's clock, which may be off: an upload the server
    // knows is going is kept whatever its file's date says.
    [Fact]
    public void Sweep_KeepsAnUploadThatsGoing_WhateverItsFilesDate()
    {
        StagedUpload upload = _service.Start(_ada, 7, _books, "Dune.epub", 5).Upload;
        _files.ModifiedTimes[upload.Path] = _time.NowMs - 30 * Day;

        _service.Sweep(_libraries.Get(_books));

        Assert.True(_files.FileExists(upload.Path));
        Assert.NotNull(_service.Get(_ada, upload.Id));
        Assert.Empty(_log.Entries);
    }

    [Fact]
    public void Sweep_FolderThatCantBeListed_IsLeftForNextTime()
    {
        _files.FailList = true;

        _service.Sweep(_libraries.Get(_books));

        Assert.Contains(_log.Entries, e => e.Message.StartsWith("Library \"Books\": couldn't clear old uploads", StringComparison.Ordinal));
    }

    private static MemoryStream Bytes(params byte[] bytes)
    {
        return new MemoryStream(bytes);
    }
}
