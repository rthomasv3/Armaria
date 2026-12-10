using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Armaria.Server.DataAccess;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Metadata.Models;
using Armaria.Server.Services;
using Armaria.Server.Services.Models;
using Armaria.UnitTests.DataAccess;
using Armaria.UnitTests.Fakes;
using Armaria.UnitTests.Imaging;
using SkiaSharp;
using Xunit;

namespace Armaria.UnitTests.Services;

// The picker over the real repositories (in-memory SQLite), a fake disk holding a small
// EPUB with a cover, and fake cover storage and source.
public sealed class CoverPickerServiceTests : IDisposable
{
    private readonly FakeLiveHints _hints = new FakeLiveHints();
    private readonly InMemoryDatabase _db = new InMemoryDatabase();
    private readonly FakeFileSystem _disk = new FakeFileSystem();
    private readonly FakeCoverService _covers = new FakeCoverService();
    private readonly FakeMetadataSource _source = new FakeMetadataSource();
    private readonly CoverPickerService _picker;
    private readonly long _library;
    private readonly UserData _user = new UserData { Username = "user", PasswordHash = "h", Role = UserRole.User };
    private readonly byte[] _embedded = TestImages.Encode(30, 45, SKColors.Teal, SKEncodedImageFormat.Jpeg);

    public CoverPickerServiceTests()
    {
        _library = ImportRepositoryTests.AddLibrary(_db);
        _user.Id = new UserRepository(_db.ConnectionManager).Add(_user);
        ImportRepository imports = new ImportRepository(_db.ConnectionManager);
        MetadataRepository rows = new MetadataRepository(_db.ConnectionManager);
        MetadataService metadata = new MetadataService(rows, imports, new FakeLookupQueue(), new FakeTimeProvider(), _hints);
        _picker = new CoverPickerService(metadata, rows, _source, _covers, _disk, new FakeLogService(), new FakeTimeProvider(), _hints);
    }

    public void Dispose()
    {
        _db.Dispose();
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ListOptions_OffersEmbeddedAndTheSourcesCovers()
    {
        ImportedIds ids = AddBook("a.epub", "9780765311788", withEmbeddedCover: true);
        _source.SourceCovers.Add(new SourceCover { Id = "15134395", FromEdition = true, PreviewUrl = "p" });

        CoverOptions options = await _picker.ListOptions(ids.BookId, ids.EditionId, _user, Token);

        Assert.Equal(CoverStatus.Success, options.Status);
        Assert.Null(options.CurrentPublicId);
        Assert.True(options.EmbeddedAvailable);
        Assert.Equal("15134395", Assert.Single(options.SourceCovers).Id);
        Assert.Equal((null, "9780765311788"), Assert.Single(_source.CoverListRequests));
    }

    [Fact]
    public async Task ListOptions_NoIsbnOrMatch_DoesntAskTheSource()
    {
        ImportedIds ids = AddBook("a.epub", null, withEmbeddedCover: false);

        CoverOptions options = await _picker.ListOptions(ids.BookId, ids.EditionId, _user, Token);

        Assert.False(options.EmbeddedAvailable);
        Assert.Empty(_source.CoverListRequests);
        Assert.Empty(options.SourceCovers);
    }

    [Fact]
    public async Task ListOptions_SourceDown_StillListsTheRest()
    {
        ImportedIds ids = AddBook("a.epub", "9780765311788", withEmbeddedCover: true);
        _source.FailEverything = true;

        CoverOptions options = await _picker.ListOptions(ids.BookId, ids.EditionId, _user, Token);

        Assert.Equal(CoverStatus.Success, options.Status);
        Assert.True(options.SourceUnavailable);
        Assert.True(options.EmbeddedAvailable);
    }

    [Fact]
    public void GetEmbedded_ServesTheImageInsideTheFile()
    {
        ImportedIds ids = AddBook("a.epub", null, withEmbeddedCover: true);

        CoverChangeResult result = _picker.GetEmbedded(ids.BookId, ids.EditionId, _user);

        Assert.Equal(_embedded, result.Image);
        Assert.Equal("image/jpeg", result.ContentType);
    }

    [Fact]
    public void GetEmbedded_FileMissing_HasNone()
    {
        ImportedIds ids = AddBook("a.epub", null, withEmbeddedCover: true);
        _disk.Files.Clear();

        Assert.Equal(CoverStatus.NoEmbeddedCover, _picker.GetEmbedded(ids.BookId, ids.EditionId, _user).Status);
    }

    [Fact]
    public async Task SetEmbedded_MakesTheSizesNow_AndShowsIt()
    {
        ImportedIds ids = AddBook("a.epub", null, withEmbeddedCover: true);

        CoverChangeResult result = await _picker.SetFromSource(ids.BookId, ids.EditionId, _user, "embedded", null, Token);

        Assert.Equal(CoverStatus.Success, result.Status);
        Assert.Equal(_embedded, Assert.Single(_covers.Stored));
        Assert.Equal(new[] { new string('a', 32) }, _covers.Made);
        EditionDetailsData edition = result.Book.Editions[0];
        Assert.Equal(new string('a', 32), edition.CoverPublicId);
        Assert.Equal(CoverSource.Embedded, edition.CoverSource);
        Assert.True(edition.CoverWidth > 0 && edition.CoverHeight > 0);
    }

    [Fact]
    public async Task SetOpenLibrary_DownloadsTheOriginal()
    {
        ImportedIds ids = AddBook("a.epub", "9780765311788", withEmbeddedCover: false);
        _source.Covers["https://covers.openlibrary.org/b/id/15134395.jpg"] = new CoverDownload { Bytes = new byte[] { 1, 2 } };

        CoverChangeResult result = await _picker.SetFromSource(ids.BookId, ids.EditionId, _user, "openlibrary", "15134395", Token);

        Assert.Equal(CoverStatus.Success, result.Status);
        Assert.Equal(CoverSource.Online, result.Book.Editions[0].CoverSource);
    }

    [Fact]
    public async Task SetFromSource_Problems_ChangeNothing()
    {
        ImportedIds ids = AddBook("a.epub", null, withEmbeddedCover: false);
        _source.Covers["https://covers.openlibrary.org/b/id/2.jpg"] = new CoverDownload { Failed = true };

        Assert.Equal(CoverStatus.NoEmbeddedCover, (await _picker.SetFromSource(ids.BookId, ids.EditionId, _user, "embedded", null, Token)).Status);
        Assert.Equal(CoverStatus.InvalidCoverId, (await _picker.SetFromSource(ids.BookId, ids.EditionId, _user, "openlibrary", "x", Token)).Status);
        Assert.Equal(CoverStatus.NotAtSource, (await _picker.SetFromSource(ids.BookId, ids.EditionId, _user, "openlibrary", "1", Token)).Status);
        Assert.Equal(CoverStatus.SourceUnavailable, (await _picker.SetFromSource(ids.BookId, ids.EditionId, _user, "openlibrary", "2", Token)).Status);
        Assert.Equal(CoverStatus.InvalidSource, (await _picker.SetFromSource(ids.BookId, ids.EditionId, _user, "google", "1", Token)).Status);
        Assert.Equal(CoverStatus.NotFound, (await _picker.SetFromSource(ids.BookId, 999, _user, "embedded", null, Token)).Status);
        Assert.Equal("0", Query("SELECT COUNT(*) FROM cover"));
    }

    [Fact]
    public void Upload_AcceptsJpegPngWebP()
    {
        ImportedIds ids = AddBook("a.epub", null, withEmbeddedCover: false);
        byte[] png = TestImages.Encode(20, 30, SKColors.Gold, SKEncodedImageFormat.Png);

        CoverChangeResult result = _picker.Upload(ids.BookId, ids.EditionId, _user, png);

        Assert.Equal(CoverStatus.Success, result.Status);
        Assert.Equal(CoverSource.Upload, result.Book.Editions[0].CoverSource);
    }

    [Fact]
    public void Upload_Problems()
    {
        ImportedIds ids = AddBook("a.epub", null, withEmbeddedCover: false);
        byte[] avif = new byte[32];
        avif[3] = 0x20;
        Encoding.ASCII.GetBytes("ftypavif").CopyTo(avif, 4);
        byte[] huge = new byte[CoverPickerService.MaxUploadBytes + 1];
        huge[0] = 0xFF;
        huge[1] = 0xD8;
        huge[2] = 0xFF;

        Assert.Equal(CoverStatus.UnsupportedFormat, _picker.Upload(ids.BookId, ids.EditionId, _user, avif).Status);
        Assert.Equal(CoverStatus.InvalidImage, _picker.Upload(ids.BookId, ids.EditionId, _user, Encoding.ASCII.GetBytes("<html>not an image</html>")).Status);
        Assert.Equal(CoverStatus.TooLarge, _picker.Upload(ids.BookId, ids.EditionId, _user, huge).Status);

        _covers.NextCover = null;   // the header reads, but Skia can't open it
        Assert.Equal(CoverStatus.InvalidImage, _picker.Upload(ids.BookId, ids.EditionId, _user, TestImages.Encode(5, 5, SKColors.Red, SKEncodedImageFormat.Jpeg)).Status);
        Assert.Equal("0", Query("SELECT COUNT(*) FROM cover"));
    }

    [Fact]
    public void Upload_SizesCantBeMade_IsInvalid_AndNoRowIsWritten()
    {
        ImportedIds ids = AddBook("a.epub", null, withEmbeddedCover: false);
        _covers.Unreadable.Add(new string('a', 32));

        CoverChangeResult result = _picker.Upload(ids.BookId, ids.EditionId, _user, TestImages.Encode(5, 5, SKColors.Red, SKEncodedImageFormat.Jpeg));

        Assert.Equal(CoverStatus.InvalidImage, result.Status);
        Assert.Equal("0", Query("SELECT COUNT(*) FROM cover"));
    }

    [Fact]
    public void Remove_GoesBackToThePlaceholder()
    {
        ImportedIds ids = AddBook("a.epub", null, withEmbeddedCover: false);
        _picker.Upload(ids.BookId, ids.EditionId, _user, TestImages.Encode(5, 5, SKColors.Red, SKEncodedImageFormat.Jpeg));

        CoverChangeResult result = _picker.Remove(ids.BookId, ids.EditionId, _user);

        Assert.Equal(CoverStatus.Success, result.Status);
        Assert.Null(result.Book.Editions[0].CoverPublicId);
        Assert.Equal("", Query($"SELECT IFNULL(cover_id, '') FROM edition WHERE id = {ids.EditionId}"));
    }

    private ImportedIds AddBook(string path, string isbn, bool withEmbeddedCover)
    {
        ImportedIds ids = LookupTestBooks.Add(_db, _library, path, isbn);
        _disk.Files["/b/" + path] = withEmbeddedCover ? EpubWithCover(_embedded) : EpubWithCover(null);
        return ids;
    }

    private static byte[] EpubWithCover(byte[] cover)
    {
        string coverItem = cover == null ? "" : @"<item id=""cover"" href=""cover.jpg"" media-type=""image/jpeg"" properties=""cover-image""/>";
        string opf = $@"<?xml version=""1.0""?>
<package xmlns=""http://www.idpf.org/2007/opf"" version=""3.0"">
  <metadata xmlns:dc=""http://purl.org/dc/elements/1.1/""><dc:title>Test Book</dc:title></metadata>
  <manifest><item id=""c1"" href=""c1.xhtml"" media-type=""application/xhtml+xml""/>{coverItem}</manifest>
  <spine><itemref idref=""c1""/></spine>
</package>";
        using MemoryStream epub = Formats.TestBooks.Epub(opf: opf);
        if (cover != null)
        {
            using ZipArchive zip = new ZipArchive(epub, ZipArchiveMode.Update, leaveOpen: true);
            using Stream entry = zip.CreateEntry("OEBPS/cover.jpg").Open();
            entry.Write(cover);
        }
        return epub.ToArray();
    }

    private string Query(string sql)
    {
        return ImportRepositoryTests.Query(_db, sql);
    }
}
