using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace Armaria.UnitTests.Formats;

// Tiny books built in memory: metadata, covers, DRM, broken structure. No fixture files:
// everything is generated here. The integration tests write them to disk too.
public static class TestBooks
{
    public const string MinimalOpf = @"<?xml version=""1.0""?>
<package xmlns=""http://www.idpf.org/2007/opf"" version=""3.0"">
  <metadata xmlns:dc=""http://purl.org/dc/elements/1.1/""><dc:title>Test Book</dc:title></metadata>
  <manifest><item id=""c1"" href=""c1.xhtml"" media-type=""application/xhtml+xml""/></manifest>
  <spine><itemref idref=""c1""/></spine>
</package>";

    // `files` adds binary entries, such as cover images.
    public static MemoryStream Epub(Dictionary<string, string> extraEntries = null, string opf = MinimalOpf, Dictionary<string, byte[]> files = null)
    {
        MemoryStream stream = new MemoryStream();
        using (ZipArchive zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add(zip, "mimetype", "application/epub+zip");
            Add(zip, "META-INF/container.xml", @"<?xml version=""1.0""?>
<container version=""1.0"" xmlns=""urn:oasis:names:tc:opendocument:xmlns:container"">
  <rootfiles><rootfile full-path=""OEBPS/content.opf"" media-type=""application/oebps-package+xml""/></rootfiles>
</container>");
            Add(zip, "OEBPS/content.opf", opf);
            Add(zip, "OEBPS/c1.xhtml", "<html xmlns=\"http://www.w3.org/1999/xhtml\"><body><p>Hello</p></body></html>");
            foreach (KeyValuePair<string, string> entry in extraEntries ?? new Dictionary<string, string>())
            {
                Add(zip, entry.Key, entry.Value);
            }
            foreach (KeyValuePair<string, byte[]> file in files ?? new Dictionary<string, byte[]>())
            {
                using Stream entry = zip.CreateEntry(file.Key).Open();
                entry.Write(file.Value);
            }
        }
        stream.Position = 0;
        return stream;
    }

    public static string EncryptionXml(string algorithm)
    {
        return $@"<?xml version=""1.0""?>
<encryption xmlns=""urn:oasis:names:tc:opendocument:xmlns:container"" xmlns:enc=""http://www.w3.org/2001/04/xmlenc#"">
  <enc:EncryptedData><enc:EncryptionMethod Algorithm=""{algorithm}""/>
    <enc:CipherData><enc:CipherReference URI=""OEBPS/c1.xhtml""/></enc:CipherData></enc:EncryptedData>
</encryption>";
    }

    // A minimal BOOKMOBI: Palm header, record 0 (PalmDOC + MOBI + EXTH), then any image
    // records (the first image record is record 1; EXTH 201 picks the cover among them).
    public static MemoryStream Mobi(int encryption, int version, string fullName, Dictionary<int, byte[]> exth, int codePage = 65001,
        IReadOnlyList<byte[]> images = null)
    {
        images ??= Array.Empty<byte[]>();
        byte[] nameBytes = codePage == 65001 ? Encoding.UTF8.GetBytes(fullName) : Encoding.Latin1.GetBytes(fullName);
        MemoryStream exthBlock = new MemoryStream();
        foreach (KeyValuePair<int, byte[]> record in exth)
        {
            WriteUInt(exthBlock, (uint)record.Key);
            WriteUInt(exthBlock, (uint)(record.Value.Length + 8));
            exthBlock.Write(record.Value);
        }
        byte[] exthRecords = exthBlock.ToArray();

        const int mobiHeaderLength = 232;
        byte[] record0 = new byte[16 + mobiHeaderLength + 12 + exthRecords.Length + nameBytes.Length + 2];
        BinaryPrimitives.WriteUInt16BigEndian(record0.AsSpan(0x00), 2);          // compression
        BinaryPrimitives.WriteUInt16BigEndian(record0.AsSpan(0x0C), (ushort)encryption);
        Encoding.ASCII.GetBytes("MOBI").CopyTo(record0, 0x10);
        BinaryPrimitives.WriteUInt32BigEndian(record0.AsSpan(0x14), mobiHeaderLength);
        BinaryPrimitives.WriteUInt32BigEndian(record0.AsSpan(0x1C), (uint)codePage);
        BinaryPrimitives.WriteUInt32BigEndian(record0.AsSpan(0x24), (uint)version);
        int exthStart = 16 + mobiHeaderLength;
        int nameOffset = exthStart + 12 + exthRecords.Length;
        BinaryPrimitives.WriteUInt32BigEndian(record0.AsSpan(0x54), (uint)nameOffset);
        BinaryPrimitives.WriteUInt32BigEndian(record0.AsSpan(0x58), (uint)nameBytes.Length);
        BinaryPrimitives.WriteUInt32BigEndian(record0.AsSpan(0x6C), images.Count > 0 ? 1u : uint.MaxValue);  // first image record
        BinaryPrimitives.WriteUInt32BigEndian(record0.AsSpan(0x80), exth.Count > 0 ? 0x40u : 0u);
        Encoding.ASCII.GetBytes("EXTH").CopyTo(record0, exthStart);
        BinaryPrimitives.WriteUInt32BigEndian(record0.AsSpan(exthStart + 4), (uint)(12 + exthRecords.Length));
        BinaryPrimitives.WriteUInt32BigEndian(record0.AsSpan(exthStart + 8), (uint)exth.Count);
        exthRecords.CopyTo(record0, exthStart + 12);
        nameBytes.CopyTo(record0, nameOffset);

        MemoryStream stream = new MemoryStream();
        int records = 1 + images.Count;
        byte[] palm = new byte[78 + 8 * records + 2];
        Encoding.ASCII.GetBytes("Test_Book").CopyTo(palm, 0);
        Encoding.ASCII.GetBytes("BOOKMOBI").CopyTo(palm, 60);
        BinaryPrimitives.WriteUInt16BigEndian(palm.AsSpan(76), (ushort)records);
        uint offset = (uint)palm.Length;
        BinaryPrimitives.WriteUInt32BigEndian(palm.AsSpan(78), offset);
        offset += (uint)record0.Length;
        for (int i = 0; i < images.Count; i++)
        {
            BinaryPrimitives.WriteUInt32BigEndian(palm.AsSpan(78 + 8 * (i + 1)), offset);
            offset += (uint)images[i].Length;
        }
        stream.Write(palm);
        stream.Write(record0);
        foreach (byte[] image in images)
        {
            stream.Write(image);
        }
        stream.Position = 0;
        return stream;
    }

    public static byte[] Utf8(string text)
    {
        return Encoding.UTF8.GetBytes(text);
    }

    private static void Add(ZipArchive zip, string name, string content)
    {
        using Stream entry = zip.CreateEntry(name).Open();
        entry.Write(Encoding.UTF8.GetBytes(content));
    }

    private static void WriteUInt(Stream stream, uint value)
    {
        Span<byte> bytes = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, value);
        stream.Write(bytes);
    }
}
