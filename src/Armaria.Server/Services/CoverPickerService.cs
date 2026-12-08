using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Armaria.Server.DataAccess.Abstractions;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Formats;
using Armaria.Server.Formats.Models;
using Armaria.Server.Imaging;
using Armaria.Server.Live;
using Armaria.Server.Logging.Abstractions;
using Armaria.Server.Metadata.Abstractions;
using Armaria.Server.Metadata.Models;
using Armaria.Server.Services.Abstractions;
using Armaria.Server.Services.Models;
using Armaria.Server.Storage.Abstractions;

namespace Armaria.Server.Services;

public sealed class CoverPickerService : ICoverPickerService
{
    public const int MaxUploadBytes = 20 * 1024 * 1024;
    public const int MaxSourceCovers = 20;

    // The default-file order: the first file with a cover inside gives the embedded one.
    private static readonly FileFormat[] FormatOrder = { FileFormat.Epub, FileFormat.Azw3, FileFormat.Mobi, FileFormat.Cbz, FileFormat.Pdf };

    private readonly IMetadataService _metadata;
    private readonly IMetadataRepository _rows;
    private readonly IMetadataSource _source;
    private readonly ICoverService _covers;
    private readonly IFileSystem _fileSystem;
    private readonly ILogService _log;
    private readonly TimeProvider _time;
    private readonly ILiveHints _hints;

    public CoverPickerService(IMetadataService metadata, IMetadataRepository rows, IMetadataSource source, ICoverService covers,
        IFileSystem fileSystem, ILogService log, TimeProvider time, ILiveHints hints)
    {
        _hints = hints;
        _metadata = metadata;
        _rows = rows;
        _source = source;
        _covers = covers;
        _fileSystem = fileSystem;
        _log = log;
        _time = time;
    }

    public async Task<CoverOptions> ListOptions(long bookId, long editionId, UserData user, CancellationToken token)
    {
        CoverOptions options = new CoverOptions { Status = CoverStatus.NotFound };
        EditionDetailsData edition = FindEdition(bookId, editionId, user);
        if (edition != null)
        {
            options.Status = CoverStatus.Success;
            options.CurrentPublicId = edition.CoverPublicId;
            options.CurrentSource = edition.CoverSource;
            options.EmbeddedAvailable = ReadEmbedded(editionId) != null;

            string isbn = MetadataText.NormalizeIsbn(edition.Edition.Isbn);
            if (edition.Edition.OpenLibraryKey != null || isbn != null)
            {
                CoverListResult listed = await _source.ListCovers(edition.Edition.OpenLibraryKey, isbn, MaxSourceCovers, token);
                options.SourceUnavailable = listed.Failed;
                options.SourceCovers.AddRange(listed.Covers);
            }
        }
        return options;
    }

    public CoverChangeResult GetEmbedded(long bookId, long editionId, UserData user)
    {
        CoverChangeResult result = new CoverChangeResult { Status = CoverStatus.NotFound };
        if (FindEdition(bookId, editionId, user) != null)
        {
            result.Image = ReadEmbedded(editionId);
            result.Status = result.Image == null ? CoverStatus.NoEmbeddedCover : CoverStatus.Success;
            result.ContentType = result.Image == null ? null : ImageFormat.ContentType(ImageFormat.Identify(result.Image));
        }
        return result;
    }

    public async Task<CoverChangeResult> SetFromSource(long bookId, long editionId, UserData user, string source, string coverId,
        CancellationToken token)
    {
        CoverChangeResult result = new CoverChangeResult { Status = CoverStatus.NotFound };
        if (FindEdition(bookId, editionId, user) != null)
        {
            if (source == "embedded")
            {
                byte[] image = ReadEmbedded(editionId);
                result = image == null ? new CoverChangeResult { Status = CoverStatus.NoEmbeddedCover }
                    : Apply(bookId, editionId, user, image, CoverSource.Embedded);
            }
            else if (source == "openlibrary")
            {
                string url = _source.CoverUrlFor(coverId);
                if (url == null)
                {
                    result.Status = CoverStatus.InvalidCoverId;
                }
                else
                {
                    CoverDownload download = await _source.DownloadCover(url, token);
                    result = download.Failed ? new CoverChangeResult { Status = CoverStatus.SourceUnavailable }
                        : download.Bytes == null ? new CoverChangeResult { Status = CoverStatus.NotAtSource }
                        : Apply(bookId, editionId, user, download.Bytes, CoverSource.Online);
                }
            }
            else
            {
                result.Status = CoverStatus.InvalidSource;
            }
        }
        return result;
    }

    public CoverChangeResult Upload(long bookId, long editionId, UserData user, byte[] image)
    {
        CoverChangeResult result = new CoverChangeResult { Status = CoverStatus.NotFound };
        if (FindEdition(bookId, editionId, user) != null)
        {
            ImageKind kind = ImageFormat.Identify(image);
            if (image != null && image.Length > MaxUploadBytes)
            {
                result.Status = CoverStatus.TooLarge;
            }
            else if (kind == ImageKind.Jpeg || kind == ImageKind.Png || kind == ImageKind.WebP)
            {
                result = Apply(bookId, editionId, user, image, CoverSource.Upload);
            }
            else
            {
                // AVIF/HEIC, or an image Skia reads but uploads don't take (GIF, BMP), is an
                // unsupported format; bytes that aren't an image at all are an invalid image.
                result.Status = kind == ImageKind.Other && CoverProcessor.ReadFullSize(image) == null ? CoverStatus.InvalidImage : CoverStatus.UnsupportedFormat;
            }
        }
        return result;
    }

    public CoverChangeResult Remove(long bookId, long editionId, UserData user)
    {
        CoverChangeResult result = new CoverChangeResult { Status = CoverStatus.NotFound };
        if (FindEdition(bookId, editionId, user) != null && _rows.SetCover(editionId, null, Now()))
        {
            result.Status = CoverStatus.Success;
            result.Book = _metadata.GetBook(bookId, user);
            _hints.BooksUpdated(bookId);
        }
        return result;
    }

    // The new cover's sizes are made here rather than by the background worker: it's one
    // image (tens of milliseconds) and the response can show it. Files written before the
    // row; an edition deleted meanwhile leaves them to the orphan cleanup.
    private CoverChangeResult Apply(long bookId, long editionId, UserData user, byte[] image, CoverSource source)
    {
        CoverChangeResult result = new CoverChangeResult { Status = CoverStatus.InvalidImage };
        CoverData cover = _covers.StoreCover(image, source);
        if (cover != null && !_covers.MakeSizes(cover.PublicId))
        {
            cover = null;
        }

        if (cover != null)
        {
            long now = Now();
            cover.ProcessedAt = now;
            if (_rows.SetCover(editionId, cover, now))
            {
                result.Status = CoverStatus.Success;
                result.Book = _metadata.GetBook(bookId, user);
                _hints.BooksUpdated(bookId);
                _log.Info($"Edition {editionId} has a new cover ({SourceName(source)}, {cover.Width}×{cover.Height})");
            }
            else
            {
                result.Status = CoverStatus.NotFound;
            }
        }
        return result;
    }

    // The cover inside the edition's first file (by the default-file order) that has one.
    // Missing files are skipped; DRM-protected files never give up their covers (the
    // readers don't read them).
    private byte[] ReadEmbedded(long editionId)
    {
        byte[] image = null;
        List<EditionFileData> files = _rows.GetFiles(editionId);
        files.Sort((a, b) => Array.IndexOf(FormatOrder, a.Format).CompareTo(Array.IndexOf(FormatOrder, b.Format)));
        foreach (EditionFileData file in files)
        {
            if (image == null && !file.Missing)
            {
                image = ReadCover(file);
            }
        }
        return image;
    }

    private byte[] ReadCover(EditionFileData file)
    {
        byte[] image = null;
        try
        {
            string path = ImportService.ResolveInsideRoot(file.LibraryRoot, file.RelativePath);
            if (_fileSystem.FileExists(path))
            {
                using Stream stream = _fileSystem.OpenRead(path);
                ReadResult read = BookFileReader.Read(stream);
                if (read.Status == ReadStatus.Read && read.Info.Protection == FileProtection.None)
                {
                    image = read.Info.Cover?.Data;
                }
            }
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException)
        {
            _log.Warn($"Reading the cover inside {file.RelativePath} failed.", e);
        }
        return image;
    }

    private EditionDetailsData FindEdition(long bookId, long editionId, UserData user)
    {
        return _metadata.GetBook(bookId, user)?.Editions.Find(e => e.Edition.Id == editionId);
    }

    private static string SourceName(CoverSource source)
    {
        return source switch
        {
            CoverSource.Embedded => "from its file",
            CoverSource.Online => "from Open Library",
            _ => "uploaded",
        };
    }

    private long Now()
    {
        return _time.GetUtcNow().ToUnixTimeMilliseconds();
    }
}
