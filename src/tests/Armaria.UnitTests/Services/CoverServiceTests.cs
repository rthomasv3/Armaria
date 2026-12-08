using System.Linq;
using Armaria.Server;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services;
using Armaria.Server.Services.Models;
using Armaria.UnitTests.Fakes;
using Armaria.UnitTests.Imaging;
using SkiaSharp;
using Xunit;

namespace Armaria.UnitTests.Services;

public sealed class CoverServiceTests
{
    private readonly FakeFileSystem _fileSystem = new FakeFileSystem();
    private readonly FakeCoverRepository _coverRows = new FakeCoverRepository();
    private readonly FakeTimeProvider _time = new FakeTimeProvider();
    private readonly CoverService _service;

    public CoverServiceTests()
    {
        _service = new CoverService(_fileSystem, new ServerConfig { DataDirectory = "/data" }, _coverRows, _time);
    }

    [Fact]
    public void StoreCover_SavesOnlyTheOriginal_WithTheFullSizeFromItsHeader()
    {
        byte[] jpeg = TestImages.Encode(1000, 2000, SKColors.Teal, SKEncodedImageFormat.Jpeg);

        CoverData cover = _service.StoreCover(jpeg, CoverSource.Embedded);

        Assert.True(CoverService.IsPublicId(cover.PublicId));
        Assert.Equal(CoverSource.Embedded, cover.Source);
        Assert.Equal(800, cover.Width);
        Assert.Equal(1600, cover.Height);
        Assert.Null(cover.ProcessedAt);
        Assert.Equal(new[] { $"/data/covers/pending/{cover.PublicId}" }, _fileSystem.Files.Keys);
        Assert.Equal(jpeg, _fileSystem.Files[$"/data/covers/pending/{cover.PublicId}"]);
        Assert.Null(_service.GetCoverFile(cover.PublicId, CoverSize.Small));
    }

    [Fact]
    public void StoreCover_IdsAreUnique()
    {
        byte[] jpeg = TestImages.Encode(100, 150, SKColors.Teal, SKEncodedImageFormat.Jpeg);

        Assert.NotEqual(_service.StoreCover(jpeg, CoverSource.Embedded).PublicId, _service.StoreCover(jpeg, CoverSource.Embedded).PublicId);
    }

    [Fact]
    public void StoreCover_NotAnImage_WritesNothing()
    {
        Assert.Null(_service.StoreCover(new byte[] { 1, 2, 3 }, CoverSource.Embedded));
        Assert.Null(_service.StoreCover(null, CoverSource.Embedded));
        Assert.Empty(_fileSystem.Files);
    }

    [Fact]
    public void MakeSizes_WritesThreeJpegs_AndDropsTheOriginal()
    {
        CoverData cover = _service.StoreCover(TestImages.Encode(1000, 1500, SKColors.Teal, SKEncodedImageFormat.Png), CoverSource.Embedded);

        Assert.True(_service.MakeSizes(cover.PublicId));

        Assert.Equal(new[] { $"/data/covers/{cover.PublicId}-300.jpg", $"/data/covers/{cover.PublicId}-600.jpg", $"/data/covers/{cover.PublicId}.jpg" },
            _fileSystem.Files.Keys.Order());
        Assert.Equal($"/data/covers/{cover.PublicId}-300.jpg", _service.GetCoverFile(cover.PublicId, CoverSize.Small));
    }

    [Fact]
    public void MakeSizes_OriginalGone_Fails()
    {
        Assert.False(_service.MakeSizes(new string('a', 32)));
        Assert.False(_service.MakeSizes("../../armaria.db"));
    }

    [Fact]
    public void GetCoverFile_FindsEachSize()
    {
        CoverData cover = _service.StoreCover(TestImages.Encode(100, 150, SKColors.Teal, SKEncodedImageFormat.Jpeg), CoverSource.Embedded);
        _service.MakeSizes(cover.PublicId);

        Assert.Equal($"/data/covers/{cover.PublicId}.jpg", _service.GetCoverFile(cover.PublicId, CoverSize.Full));
        Assert.Equal($"/data/covers/{cover.PublicId}-600.jpg", _service.GetCoverFile(cover.PublicId, CoverSize.Medium));
        Assert.Equal($"/data/covers/{cover.PublicId}-300.jpg", _service.GetCoverFile(cover.PublicId, CoverSize.Small));
    }

    [Theory]
    [InlineData("0123456789abcdef0123456789abcdef")]      // well-formed but not stored
    [InlineData("0123456789ABCDEF0123456789ABCDEF")]      // uppercase
    [InlineData("../../armaria.db")]
    [InlineData("0123456789abcdef")]
    [InlineData(null)]
    public void GetCoverFile_UnknownOrMalformed_IsNull(string publicId)
    {
        _fileSystem.Files["/data/covers/../../armaria.db.jpg"] = new byte[1];

        Assert.Null(_service.GetCoverFile(publicId, CoverSize.Full));
    }

    [Fact]
    public void RemoveOrphans_DeletesOldFilesWithNoCoverRow_AndNothingElse()
    {
        string used = new string('a', 32);
        string orphan = new string('b', 32);
        string fresh = new string('c', 32);
        _coverRows.PublicIds.Add(used);
        long old = _time.NowMs - 2 * 3600 * 1000;
        foreach (string id in new[] { used, orphan, fresh })
        {
            foreach (string suffix in new[] { "", "-600", "-300" })
            {
                string path = $"/data/covers/{id}{suffix}.jpg";
                _fileSystem.WriteAllBytes(path, new byte[1]);
                _fileSystem.ModifiedTimes[path] = id == fresh ? _time.NowMs - 60_000 : old;
            }
        }
        _fileSystem.WriteAllBytes("/data/covers/notes.txt", new byte[1]);
        _fileSystem.ModifiedTimes["/data/covers/notes.txt"] = old;
        // Waiting originals: one with a row, one without (an unused one), one too new to judge.
        string waiting = new string('d', 32);
        string unused = new string('e', 32);
        _coverRows.PublicIds.Add(waiting);
        foreach (string id in new[] { waiting, unused, fresh })
        {
            _fileSystem.WriteAllBytes($"/data/covers/pending/{id}", new byte[1]);
            _fileSystem.ModifiedTimes[$"/data/covers/pending/{id}"] = id == fresh ? _time.NowMs - 60_000 : old;
        }

        int removed = _service.RemoveOrphans();

        Assert.Equal(2, removed);
        Assert.Equal(1, _coverRows.DeleteUnusedCalls);
        Assert.True(_fileSystem.FileExists($"/data/covers/pending/{waiting}"));
        Assert.False(_fileSystem.FileExists($"/data/covers/pending/{unused}"));
        Assert.True(_fileSystem.FileExists($"/data/covers/pending/{fresh}"));
        Assert.False(_fileSystem.FileExists($"/data/covers/{orphan}-300.jpg"));
        Assert.False(_fileSystem.FileExists($"/data/covers/{orphan}.jpg"));
        Assert.True(_fileSystem.FileExists($"/data/covers/{used}.jpg"));
        Assert.True(_fileSystem.FileExists($"/data/covers/{fresh}-600.jpg"));
        Assert.True(_fileSystem.FileExists("/data/covers/notes.txt"));
    }
}
