using System.Collections.Generic;
using System.IO;
using Armaria.Server.DataAccess.Abstractions;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Formats.Cbz;
using Armaria.Server.Imaging;
using Armaria.Server.Scanning;
using Armaria.Server.Services.Abstractions;
using Armaria.Server.Services.Models;
using Armaria.Server.Storage.Abstractions;

namespace Armaria.Server.Services;

public sealed class ComicPageService : IComicPageService
{
    // The widths a page is shrunk to: 320 for the scrubber's thumbnails, then the reader's
    // screen widths × devicePixelRatio, snapped up so each page has few cached variants.
    public static readonly int[] WidthSteps = { 320, 640, 960, 1280, 1600, 1920, 2560 };

    // No real page is near this; a zip claiming one is broken or hostile.
    private const long MaxPageBytes = 64 * 1024 * 1024;

    private readonly IBookRepository _books;
    private readonly IFileSystem _fileSystem;

    public ComicPageService(IBookRepository books, IFileSystem fileSystem)
    {
        _books = books;
        _fileSystem = fileSystem;
    }

    public ComicPagesData ListPages(long bookId, long fileId, UserData user)
    {
        ComicPagesData pages = null;
        ComicFileData file = FindFile(bookId, fileId, user, out _);
        if (file != null)
        {
            pages = new ComicPagesData { ReadingDirection = file.ReadingDirection, Pages = _books.ListComicPages(file.StoredFileId) };
        }
        return pages;
    }

    public ComicPageSource FindPage(long bookId, long fileId, int index, int? width, UserData user, bool jpeg = false)
    {
        ComicPageSource source = null;
        ComicFileData file = FindFile(bookId, fileId, user, out string fullPath);
        ComicPageData page = file == null || index < 0 ? null : _books.GetComicPage(file.StoredFileId, index);
        if (page?.EntryName != null)
        {
            int? step = width == null ? null : SnapWidth(width.Value, page.Width);
            string tag = file.Sha256 + "-" + index + (step == null ? "" : "-" + step) + (jpeg ? "-jpeg" : "");
            source = new ComicPageSource
            {
                FullPath = fullPath,
                EntryName = page.EntryName,
                Width = step,
                ETag = $"\"{tag}\"",
                Jpeg = jpeg,
                EditionId = file.EditionId,
                Index = index,
                PageCount = file.PageCount,
            };
        }
        return source;
    }

    public ComicPageImage ReadPage(ComicPageSource page)
    {
        ComicPageImage image = null;
        byte[] original;
        using (Stream stream = _fileSystem.OpenRead(page.FullPath))
        {
            original = CbzReader.ReadEntry(stream, page.EntryName, MaxPageBytes);
        }
        if (original != null)
        {
            // A page Skia can't decode still goes out as it is: the browser shows what it can.
            PageKind kind = PageImage.Identify(original);
            byte[] converted;
            if (page.Jpeg)
            {
                bool allowed = kind == PageKind.Jpeg || kind == PageKind.Png || kind == PageKind.Gif;
                converted = page.Width != null || !allowed ? PageResizer.ToJpeg(original, page.Width) : null;
            }
            else
            {
                converted = page.Width == null ? null : PageResizer.ToWebP(original, page.Width.Value);
            }
            image = converted != null
                ? new ComicPageImage { Data = converted, ContentType = page.Jpeg ? "image/jpeg" : "image/webp" }
                : new ComicPageImage { Data = original, ContentType = ContentType(kind) };
        }
        return image;
    }

    // The smallest step at least as wide as asked; null (the original) when that step isn't
    // narrower than the page itself, or the request is wider than every step.
    public static int? SnapWidth(int requested, int pageWidth)
    {
        int? step = null;
        for (int i = WidthSteps.Length - 1; i >= 0; i--)
        {
            if (WidthSteps[i] >= requested)
            {
                step = WidthSteps[i];
            }
        }
        return step != null && step.Value < pageWidth ? step : null;
    }

    private ComicFileData FindFile(long bookId, long fileId, UserData user, out string fullPath)
    {
        ComicFileData file = _books.GetComicFile(bookId, fileId, user.Id);
        fullPath = file == null || !FileClassifier.ReadsAsPages(file.Format, file.LibraryType)
            ? null
            : BookService.InLibrary(file.LibraryRoot, file.RelativePath);
        bool usable = fullPath != null && _fileSystem.FileExists(fullPath);
        return usable ? file : null;
    }

    private static string ContentType(PageKind kind)
    {
        return kind switch
        {
            PageKind.Jpeg => "image/jpeg",
            PageKind.Png => "image/png",
            PageKind.WebP => "image/webp",
            PageKind.Gif => "image/gif",
            _ => "application/octet-stream",
        };
    }
}
