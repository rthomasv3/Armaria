using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Formats.Models;

namespace Armaria.Server.Formats.Cbz;

// CBZ: a zip of page images with an optional ComicInfo.xml. Pages are JPEG, PNG, WebP or
// GIF, recognized by their header bytes and
// sorted naturally by their full path inside the zip; each page's size comes from its header.
// Any other image format makes the whole file Unsupported (never pages silently skipped).
// Ignored: __MACOSX/, names starting with ".", and entries that aren't images.
public static class CbzReader
{
    private const string ComicInfoName = "ComicInfo.xml";
    private const long MaxCoverBytes = 20 * 1024 * 1024;

    // Unsupported when the zip holds no pages or pages in a format we can't show; throws
    // BookFormatException when the zip or a page header is broken.
    public static ReadResult Read(Stream stream)
    {
        ReadResult result;
        ZipArchive zip;
        stream.Position = 0;
        try
        {
            zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        }
        catch (InvalidDataException e)
        {
            throw new BookFormatException("Not a readable zip archive.", e);
        }

        using (zip)
        {
            try
            {
                result = ReadPages(zip);
            }
            catch (Exception e) when (e is InvalidDataException || e is EndOfStreamException)
            {
                throw new BookFormatException("A page in the zip archive can't be read.", e);
            }
        }
        return result;
    }

    // Only ComicInfo's Series, Volume and Number, without touching the pages: what the scanner
    // needs again for a known file whose path can't place it alone. Null when there's no
    // readable ComicInfo.xml, or the stream isn't a readable zip.
    public static ComicInfoNames ReadComicInfoNames(Stream stream)
    {
        ComicInfoNames names = null;
        try
        {
            stream.Position = 0;
            using ZipArchive zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
            ZipArchiveEntry entry = null;
            foreach (ZipArchiveEntry candidate in zip.Entries)
            {
                if (entry == null && string.Equals(candidate.FullName.Replace('\\', '/'), ComicInfoName, StringComparison.OrdinalIgnoreCase))
                {
                    entry = candidate;
                }
            }
            XDocument document = entry == null || entry.IsEncrypted ? null : LoadComicInfo(entry);
            if (document != null)
            {
                BookFileInfo info = new BookFileInfo();
                ComicInfoReader.Read(document, info, new ComicPages());
                names = info.Comic;
            }
        }
        catch (Exception e) when (e is InvalidDataException || e is EndOfStreamException)
        {
            names = null;
        }
        return names;
    }

    // One entry's bytes, by its path as Read recorded it ("/" separators): the page
    // endpoint's read. Null when the stream isn't a readable zip, there's no such entry,
    // it's encrypted, or it's over maxBytes (a size the zip states, so a lying entry can't
    // make us allocate more).
    public static byte[] ReadEntry(Stream stream, string entryName, long maxBytes)
    {
        byte[] data = null;
        try
        {
            stream.Position = 0;
            using ZipArchive zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
            // Usually an exact match; a zip written with "\" separators needs the search.
            ZipArchiveEntry entry = zip.GetEntry(entryName);
            for (int i = 0; entry == null && i < zip.Entries.Count; i++)
            {
                if (zip.Entries[i].FullName.Replace('\\', '/') == entryName)
                {
                    entry = zip.Entries[i];
                }
            }
            if (entry != null && !entry.IsEncrypted && entry.Length <= maxBytes)
            {
                data = new byte[entry.Length];
                using Stream input = entry.Open();
                input.ReadExactly(data);
            }
        }
        catch (Exception e) when (e is InvalidDataException || e is EndOfStreamException)
        {
            data = null;
        }
        return data;
    }

    private static ReadResult ReadPages(ZipArchive zip)
    {
        ReadResult result = null;
        List<Page> pages = new List<Page>();
        ZipArchiveEntry comicInfo = null;
        bool encrypted = false;
        foreach (ZipArchiveEntry entry in zip.Entries)
        {
            string path = entry.FullName.Replace('\\', '/');
            if (result != null || IsIgnored(path))
            {
                // Nothing more to read, or not a page.
            }
            else if (string.Equals(path, ComicInfoName, StringComparison.OrdinalIgnoreCase))
            {
                comicInfo = entry;
            }
            else if (entry.IsEncrypted)
            {
                encrypted = true;
            }
            else
            {
                Page page = ReadPage(entry, path, out PageKind kind);
                if (page != null)
                {
                    pages.Add(page);
                }
                else if (kind != PageKind.NotImage)
                {
                    result = new ReadResult
                    {
                        Status = ReadStatus.Unsupported,
                        Problem = $"Pages in {PageImage.Name(kind)} aren't supported ({path}).",
                    };
                }
            }
        }

        if (result == null && encrypted)
        {
            // Pages behind a zip password: report it like a password-protected PDF.
            result = new ReadResult { Status = ReadStatus.Read, Info = new BookFileInfo { Format = FileFormat.Cbz, Protection = FileProtection.Password } };
        }
        else if (result == null && pages.Count == 0)
        {
            result = new ReadResult { Status = ReadStatus.Unsupported, Problem = "A zip archive that's neither an EPUB nor a comic (no page images)." };
        }
        else if (result == null)
        {
            pages.Sort((a, b) => NaturalOrder.Instance.Compare(a.Path, b.Path));
            result = new ReadResult { Status = ReadStatus.Read, Info = Describe(pages, comicInfo) };
        }
        return result;
    }

    private static BookFileInfo Describe(List<Page> pages, ZipArchiveEntry comicInfoEntry)
    {
        BookFileInfo info = new BookFileInfo { Format = FileFormat.Cbz, PageCount = pages.Count };
        ComicPages flags = new ComicPages();
        XDocument comicInfo = LoadComicInfo(comicInfoEntry);
        if (comicInfo != null)
        {
            ComicInfoReader.Read(comicInfo, info, flags);
        }

        for (int i = 0; i < pages.Count; i++)
        {
            info.Resources.Add(new ResourceInfo
            {
                Index = i,
                // Progress is by page count, as for PDFs.
                SizeBytes = 1,
                EntryName = pages[i].Path,
                Width = pages[i].Width,
                Height = pages[i].Height,
                DoublePage = flags.DoublePages.Contains(i),
            });
        }

        int coverIndex = flags.FrontCover != null && flags.FrontCover.Value < pages.Count ? flags.FrontCover.Value : 0;
        info.Cover = ReadCover(pages[coverIndex].Entry);
        return info;
    }

    // Null for an entry that isn't a page; `kind` says what it was.
    private static Page ReadPage(ZipArchiveEntry entry, string path, out PageKind kind)
    {
        (int Width, int Height)? size = ReadPageSize(entry, path, out kind);
        return size == null ? null : new Page { Path = path, Entry = entry, Width = size.Value.Width, Height = size.Value.Height };
    }

    // A page image's pixel size, from its header; null for an entry that isn't a page image
    // (`kind` says what it was). Also how an EPUB's page images are read in a Comics library.
    internal static (int Width, int Height)? ReadPageSize(ZipArchiveEntry entry, string path, out PageKind kind)
    {
        (int Width, int Height)? size = null;
        using Stream input = entry.Open();
        using BufferedStream buffered = new BufferedStream(input, 4096);
        byte[] head = new byte[PageImage.SniffBytes];
        int length = buffered.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
        kind = PageImage.Identify(head.AsSpan(0, length));
        if (PageImage.IsPage(kind))
        {
            size = PageImage.ReadSize(kind, head.AsSpan(0, length), buffered)
                ?? throw new BookFormatException($"The page '{path}' has an unreadable image header.");
        }
        return size;
    }

    // Folders (entries ending in "/"), macOS's resource forks and hidden files.
    private static bool IsIgnored(string path)
    {
        bool ignored = path.Length == 0 || path.EndsWith('/');
        foreach (string part in path.Split('/'))
        {
            ignored = ignored || part.StartsWith('.') || string.Equals(part, "__MACOSX", StringComparison.OrdinalIgnoreCase);
        }
        return ignored;
    }

    // A ComicInfo.xml that isn't well-formed is treated as missing: the pages still read fine,
    // so a broken tag file shouldn't keep the comic out of the library.
    private static XDocument LoadComicInfo(ZipArchiveEntry entry)
    {
        XDocument document = null;
        if (entry != null)
        {
            // No DTDs or external entities: comic files are untrusted input.
            XmlReaderSettings settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null };
            using Stream input = entry.Open();
            using XmlReader reader = XmlReader.Create(input, settings);
            try
            {
                document = XDocument.Load(reader);
            }
            catch (XmlException)
            {
                document = null;
            }
        }
        return document;
    }

    private static CoverImage ReadCover(ZipArchiveEntry entry)
    {
        CoverImage cover = null;
        if (entry.Length > 0 && entry.Length <= MaxCoverBytes)
        {
            byte[] data = new byte[entry.Length];
            using Stream input = entry.Open();
            input.ReadExactly(data);
            cover = new CoverImage { Data = data };
        }
        return cover;
    }

    private sealed class Page
    {
        public string Path { get; set; }
        public ZipArchiveEntry Entry { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
    }
}
