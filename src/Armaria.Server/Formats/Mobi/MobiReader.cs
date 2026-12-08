using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Formats.Models;

namespace Armaria.Server.Formats.Mobi;

// MOBI 6 and KF8/AZW3 (Palm database + MOBI header + EXTH metadata). Record 0 holds
// everything we need; the text itself is never read here (the client renders it and
// reports its sections).
public static class MobiReader
{
    private const int PdbHeaderSize = 78;
    private const long MaxCoverBytes = 20 * 1024 * 1024;

    // EXTH record types used here.
    private const int ExthAuthor = 100;
    private const int ExthPublisher = 101;
    private const int ExthDescription = 103;
    private const int ExthIsbn = 104;
    private const int ExthSubject = 105;
    private const int ExthPublishingDate = 106;
    private const int ExthContributor = 108;
    private const int ExthKf8Boundary = 121;
    private const int ExthCoverOffset = 201;
    private const int ExthThumbnailOffset = 202;
    private const int ExthUpdatedTitle = 503;
    private const int ExthLanguage = 524;

    public static BookFileInfo Read(Stream stream)
    {
        byte[] header = ReadAt(stream, 0, PdbHeaderSize);
        if (header.Length < PdbHeaderSize || Encoding.ASCII.GetString(header, 60, 8) != "BOOKMOBI")
        {
            throw new BookFormatException("Not a MOBI file (no BOOKMOBI Palm database header).");
        }

        int recordCount = BinaryPrimitives.ReadUInt16BigEndian(header.AsSpan(76));
        byte[] recordList = ReadAt(stream, PdbHeaderSize, recordCount * 8);
        if (recordCount < 1 || recordList.Length < recordCount * 8)
        {
            throw new BookFormatException("The MOBI record list is truncated.");
        }
        long[] offsets = new long[recordCount + 1];
        for (int i = 0; i < recordCount; i++)
        {
            offsets[i] = BinaryPrimitives.ReadUInt32BigEndian(recordList.AsSpan(i * 8));
        }
        offsets[recordCount] = stream.Length;

        byte[] record0 = ReadRecord(stream, offsets, 0);
        if (record0.Length < 0x84 || Encoding.ASCII.GetString(record0, 0x10, 4) != "MOBI")
        {
            throw new BookFormatException("Record 0 has no MOBI header.");
        }

        int encryption = BinaryPrimitives.ReadUInt16BigEndian(record0.AsSpan(0x0C));
        int headerLength = (int)BinaryPrimitives.ReadUInt32BigEndian(record0.AsSpan(0x14));
        int codePage = (int)BinaryPrimitives.ReadUInt32BigEndian(record0.AsSpan(0x1C));
        int version = (int)BinaryPrimitives.ReadUInt32BigEndian(record0.AsSpan(0x24));
        int fullNameOffset = (int)BinaryPrimitives.ReadUInt32BigEndian(record0.AsSpan(0x54));
        int fullNameLength = (int)BinaryPrimitives.ReadUInt32BigEndian(record0.AsSpan(0x58));
        long firstImage = BinaryPrimitives.ReadUInt32BigEndian(record0.AsSpan(0x6C));
        bool hasExth = (BinaryPrimitives.ReadUInt32BigEndian(record0.AsSpan(0x80)) & 0x40) != 0;

        Dictionary<int, List<byte[]>> exth = hasExth ? ReadExth(record0, 0x10 + headerLength) : new Dictionary<int, List<byte[]>>();
        Func<byte[], string> decode = bytes => Decode(bytes, codePage);

        BookFileInfo info = new BookFileInfo
        {
            // KF8 (AZW3): header version 8, or a combo file carrying a KF8 section.
            Format = version >= 8 || HasKf8Boundary(exth) ? FileFormat.Azw3 : FileFormat.Mobi,
            // 1 = old Mobipocket encryption, 2 = Mobipocket/Kindle DRM.
            Protection = encryption == 0 ? FileProtection.None : FileProtection.Drm,
        };

        string fullName = fullNameOffset > 0 && fullNameOffset + fullNameLength <= record0.Length
            ? decode(record0.AsSpan(fullNameOffset, fullNameLength).ToArray())
            : null;
        info.Title = MetadataText.Clean(First(exth, ExthUpdatedTitle, decode)) ?? MetadataText.Clean(fullName);
        info.Publisher = MetadataText.Clean(First(exth, ExthPublisher, decode));
        info.Description = MetadataText.HtmlToText(First(exth, ExthDescription, decode));
        info.PublishedYear = MetadataText.ParseYear(First(exth, ExthPublishingDate, decode));
        info.Language = MetadataText.Clean(First(exth, ExthLanguage, decode));
        foreach (string isbn in All(exth, ExthIsbn, decode))
        {
            info.Isbn = MetadataText.NormalizeIsbn(isbn);
            if (info.Isbn != null)
            {
                break;
            }
        }

        foreach (string author in All(exth, ExthAuthor, decode))
        {
            AddPerson(info, author, "aut");
        }
        foreach (string contributor in All(exth, ExthContributor, decode))
        {
            // Conversion tools sign the file here ("calibre (2.6.0) [http://...]").
            if (!IsSoftwareSignature(contributor))
            {
                AddPerson(info, contributor, "ctb");
            }
        }
        foreach (string subject in All(exth, ExthSubject, decode))
        {
            string text = MetadataText.Clean(subject);
            if (text != null && !info.Subjects.Exists(s => string.Equals(s, text, StringComparison.OrdinalIgnoreCase)))
            {
                info.Subjects.Add(text);
            }
        }

        if (info.Protection == FileProtection.None)
        {
            info.Cover = ReadCover(stream, offsets, firstImage, exth);
        }
        return info;
    }

    // Each EXTH record type can appear several times (one author per record).
    private static Dictionary<int, List<byte[]>> ReadExth(byte[] record0, int start)
    {
        Dictionary<int, List<byte[]>> records = new Dictionary<int, List<byte[]>>();
        if (start + 12 <= record0.Length && Encoding.ASCII.GetString(record0, start, 4) == "EXTH")
        {
            int count = (int)BinaryPrimitives.ReadUInt32BigEndian(record0.AsSpan(start + 8));
            int position = start + 12;
            for (int i = 0; i < count && position + 8 <= record0.Length; i++)
            {
                int type = (int)BinaryPrimitives.ReadUInt32BigEndian(record0.AsSpan(position));
                int length = (int)BinaryPrimitives.ReadUInt32BigEndian(record0.AsSpan(position + 4));
                if (length < 8 || position + length > record0.Length)
                {
                    break;
                }
                if (!records.TryGetValue(type, out List<byte[]> list))
                {
                    list = new List<byte[]>();
                    records[type] = list;
                }
                list.Add(record0.AsSpan(position + 8, length - 8).ToArray());
                position += length;
            }
        }
        return records;
    }

    private static bool HasKf8Boundary(Dictionary<int, List<byte[]>> exth)
    {
        bool found = false;
        if (exth.TryGetValue(ExthKf8Boundary, out List<byte[]> values) && values[0].Length == 4)
        {
            found = BinaryPrimitives.ReadUInt32BigEndian(values[0]) != uint.MaxValue;
        }
        return found;
    }

    // The cover record is the first image record plus EXTH 201 (or the thumbnail's 202).
    private static CoverImage ReadCover(Stream stream, long[] offsets, long firstImage, Dictionary<int, List<byte[]>> exth)
    {
        CoverImage cover = null;
        uint? offset = ReadUInt(exth, ExthCoverOffset) ?? ReadUInt(exth, ExthThumbnailOffset);
        long recordCount = offsets.Length - 1;
        if (offset != null && offset != uint.MaxValue && firstImage < recordCount && firstImage + offset.Value < recordCount)
        {
            int index = (int)(firstImage + offset.Value);
            if (offsets[index + 1] - offsets[index] <= MaxCoverBytes)
            {
                byte[] data = ReadRecord(stream, offsets, index);
                string mediaType = ImageMediaType(data);
                if (mediaType != null)
                {
                    cover = new CoverImage { Data = data, MediaType = mediaType };
                }
            }
        }
        return cover;
    }

    private static string ImageMediaType(byte[] data)
    {
        string type = null;
        if (data.Length > 4)
        {
            if (data[0] == 0xFF && data[1] == 0xD8)
            {
                type = "image/jpeg";
            }
            else if (data[0] == 0x89 && data[1] == 'P' && data[2] == 'N' && data[3] == 'G')
            {
                type = "image/png";
            }
            else if (data[0] == 'G' && data[1] == 'I' && data[2] == 'F')
            {
                type = "image/gif";
            }
        }
        return type;
    }

    private static uint? ReadUInt(Dictionary<int, List<byte[]>> exth, int type)
    {
        uint? value = null;
        if (exth.TryGetValue(type, out List<byte[]> values) && values[0].Length == 4)
        {
            value = BinaryPrimitives.ReadUInt32BigEndian(values[0]);
        }
        return value;
    }

    private static void AddPerson(BookFileInfo info, string rawName, string role)
    {
        string name = MetadataText.Clean(rawName);
        if (name != null && !info.Contributors.Exists(c => c.Role == role && string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            info.Contributors.Add(new ContributorInfo { Name = name, Role = role });
        }
    }

    private static bool IsSoftwareSignature(string contributor)
    {
        string value = contributor.Trim();
        return value.StartsWith("calibre (", StringComparison.OrdinalIgnoreCase)
            || value.StartsWith("kindlegen", StringComparison.OrdinalIgnoreCase)
            || value.Contains("[http", StringComparison.OrdinalIgnoreCase);
    }

    private static string First(Dictionary<int, List<byte[]>> exth, int type, Func<byte[], string> decode)
    {
        return exth.TryGetValue(type, out List<byte[]> values) ? decode(values[0]) : null;
    }

    private static IEnumerable<string> All(Dictionary<int, List<byte[]>> exth, int type, Func<byte[], string> decode)
    {
        List<string> texts = new List<string>();
        if (exth.TryGetValue(type, out List<byte[]> values))
        {
            foreach (byte[] value in values)
            {
                texts.Add(decode(value));
            }
        }
        return texts;
    }

    // MOBI text is UTF-8 (65001) or Windows-1252 (1252). 1252 differs from Latin-1 only
    // in 0x80-0x9F, so it's mapped here rather than pulling in the code-page tables.
    public static string Decode(byte[] bytes, int codePage)
    {
        string text;
        if (codePage == 65001)
        {
            text = Encoding.UTF8.GetString(bytes);
        }
        else
        {
            char[] chars = new char[bytes.Length];
            for (int i = 0; i < bytes.Length; i++)
            {
                byte b = bytes[i];
                chars[i] = b >= 0x80 && b <= 0x9F ? Windows1252High[b - 0x80] : (char)b;
            }
            text = new string(chars);
        }
        return text.TrimEnd('\0');
    }

    private static readonly char[] Windows1252High =
    {
        '€', '\u0081', '‚', 'ƒ', '„', '…', '†', '‡',
        'ˆ', '‰', 'Š', '‹', 'Œ', '\u008D', 'Ž', '\u008F',
        '\u0090', '‘', '’', '“', '”', '•', '–', '—',
        '˜', '™', 'š', '›', 'œ', '\u009D', 'ž', 'Ÿ',
    };

    private static byte[] ReadRecord(Stream stream, long[] offsets, int index)
    {
        long start = offsets[index];
        long end = offsets[index + 1];
        if (start > end || end > stream.Length)
        {
            throw new BookFormatException($"MOBI record {index} points outside the file.");
        }
        return ReadAt(stream, start, (int)(end - start));
    }

    private static byte[] ReadAt(Stream stream, long position, int count)
    {
        byte[] buffer = new byte[count];
        stream.Position = position;
        int read = stream.ReadAtLeast(buffer, count, throwOnEndOfStream: false);
        return read == count ? buffer : buffer.AsSpan(0, read).ToArray();
    }
}
