using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Formats.Cbz;
using Armaria.Server.Formats.Epub;
using Armaria.Server.Formats.Mobi;
using Armaria.Server.Formats.Models;
using Armaria.Server.Formats.Pdf;

namespace Armaria.Server.Formats;

// Picks the reader from the file's content, never its extension (files get renamed, and
// EPUB content files can have none at all). The library's type matters for one thing: an
// EPUB in a Comics library is read as a comic, its pages the images its spine shows.
public static class BookFileReader
{
    private const int SniffBytes = 1024;

    public static ReadResult Read(Stream stream)
    {
        return Read(stream, LibraryType.Books);
    }

    public static ReadResult Read(Stream stream, LibraryType type)
    {
        ReadResult result;
        try
        {
            byte[] head = new byte[SniffBytes];
            stream.Position = 0;
            int length = stream.ReadAtLeast(head, SniffBytes, throwOnEndOfStream: false);
            ReadOnlySpan<byte> start = head.AsSpan(0, length);

            if (start.StartsWith("PK\u0003\u0004"u8))
            {
                if (!IsEpub(stream))
                {
                    result = CbzReader.Read(stream);
                }
                else
                {
                    result = type == LibraryType.Comics ? EpubReader.ReadComic(stream) : Success(EpubReader.Read(stream));
                }
            }
            else if (length >= 68 && Encoding.ASCII.GetString(head, 60, 8) == "BOOKMOBI")
            {
                result = Success(MobiReader.Read(stream));
            }
            else if (start.IndexOf("%PDF-"u8) >= 0)
            {
                result = Success(PdfReader.Read(stream));
            }
            else if (length >= 68 && Encoding.ASCII.GetString(head, 60, 8) == "TEXtREAd")
            {
                result = Unsupported("A PalmDOC file without MOBI metadata.");
            }
            else if (start.StartsWith("TPZ"u8))
            {
                result = Unsupported("A Kindle Topaz file.");
            }
            else
            {
                result = Unsupported("Not an EPUB, MOBI, AZW3, PDF or CBZ file.");
            }
        }
        catch (BookFormatException e)
        {
            result = new ReadResult { Status = ReadStatus.Broken, Problem = e.Message };
        }
        return result;
    }

    // An EPUB names its package in META-INF/container.xml; other zips (CBZ) don't.
    private static bool IsEpub(Stream stream)
    {
        bool epub = false;
        stream.Position = 0;
        try
        {
            using ZipArchive zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
            epub = zip.GetEntry("META-INF/container.xml") != null;
        }
        catch (InvalidDataException e)
        {
            throw new BookFormatException("Not a readable zip archive.", e);
        }
        stream.Position = 0;
        return epub;
    }

    private static ReadResult Success(BookFileInfo info)
    {
        return new ReadResult { Status = ReadStatus.Read, Info = info };
    }

    private static ReadResult Unsupported(string problem)
    {
        return new ReadResult { Status = ReadStatus.Unsupported, Problem = problem };
    }
}
