using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace Armaria.UnitTests.Formats;

// CBZs and comic EPUBs built in memory, with page "images" that are only as much of each
// format's header as the reader looks at (the reader never decodes pages).
public static class TestComics
{
    public static MemoryStream Cbz(params (string Name, byte[] Data)[] entries)
    {
        MemoryStream stream = new MemoryStream();
        using (ZipArchive zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach ((string name, byte[] data) in entries)
            {
                ZipArchiveEntry entry = zip.CreateEntry(name);
                using Stream output = entry.Open();
                output.Write(data);
            }
        }
        stream.Position = 0;
        return stream;
    }

    // A comic EPUB as stores sell manga: fixed layout, a right-to-left spine unless told
    // otherwise, and for each image (stored as OEBPS/image/<name>) one page,
    // OEBPS/xhtml/p<index>.xhtml, showing it in an SVG. `pages` replaces a page's XHTML by
    // its index; `metadata` adds to the package's metadata.
    public static MemoryStream Epub((string Name, byte[] Data)[] images, bool rightToLeft = true,
        Dictionary<int, string> pages = null, string metadata = "")
    {
        StringBuilder manifest = new StringBuilder();
        StringBuilder spine = new StringBuilder();
        Dictionary<string, string> entries = new Dictionary<string, string>();
        Dictionary<string, byte[]> files = new Dictionary<string, byte[]>();
        for (int i = 0; i < images.Length; i++)
        {
            manifest.Append($@"<item id=""p{i}"" href=""xhtml/p{i}.xhtml"" media-type=""application/xhtml+xml"" properties=""svg""/>");
            spine.Append($@"<itemref idref=""p{i}"" properties=""{(i % 2 == 0 ? "page-spread-right" : "page-spread-left")}""/>");
            entries[$"OEBPS/xhtml/p{i}.xhtml"] = pages != null && pages.TryGetValue(i, out string page) ? page : EpubPage(SvgImage(images[i].Name));
            files[$"OEBPS/image/{images[i].Name}"] = images[i].Data;
        }
        string opf = $@"<?xml version=""1.0""?>
<package xmlns=""http://www.idpf.org/2007/opf"" version=""3.0"" prefix=""rendition: http://www.idpf.org/vocab/rendition/#"">
  <metadata xmlns:dc=""http://purl.org/dc/elements/1.1/"">
    <dc:title>Harbor Lights (Manga) Volume 1</dc:title>
    <dc:creator id=""artist"">Mina Sato</dc:creator>
    <meta refines=""#artist"" property=""role"" scheme=""marc:relators"">art</meta>
    <meta property=""rendition:layout"">pre-paginated</meta>
    {metadata}
  </metadata>
  <manifest>{manifest}</manifest>
  <spine{(rightToLeft ? @" page-progression-direction=""rtl""" : "")}>{spine}</spine>
</package>";
        return TestBooks.Epub(entries, opf, files);
    }

    // A comic EPUB page around `body`.
    public static string EpubPage(string body)
    {
        return $@"<?xml version=""1.0"" encoding=""UTF-8""?>
<html xmlns=""http://www.w3.org/1999/xhtml"">
  <head><title>Harbor Lights (Manga) Volume 1</title><meta name=""viewport"" content=""width=985, height=1400""/></head>
  <body>{body}</body>
</html>";
    }

    // The image of a page, as a fixed-layout EPUB wraps it.
    public static string SvgImage(string name)
    {
        return $@"<svg xmlns=""http://www.w3.org/2000/svg"" xmlns:xlink=""http://www.w3.org/1999/xlink"" width=""100%"" height=""100%"" viewBox=""0 0 985 1400""><image width=""985"" height=""1400"" xlink:href=""../image/{name}""/></svg>";
    }

    public static (string, byte[]) Text(string name, string text)
    {
        return (name, Encoding.UTF8.GetBytes(text));
    }

    // SOI, an APP0 segment, `padding` bytes of APP1 (like a large EXIF block), then SOF0.
    public static byte[] Jpeg(int width, int height, int padding = 0)
    {
        MemoryStream jpeg = new MemoryStream();
        jpeg.Write(new byte[] { 0xFF, 0xD8 });
        jpeg.Write(new byte[] { 0xFF, 0xE0, 0x00, 0x10, (byte)'J', (byte)'F', (byte)'I', (byte)'F', 0, 1, 1, 0, 0, 1, 0, 1, 0, 0 });
        int remaining = padding;
        while (remaining > 0)
        {
            int chunk = Math.Min(remaining, 60000);
            jpeg.Write(new byte[] { 0xFF, 0xE1 });
            WriteUInt16BigEndian(jpeg, chunk + 2);
            jpeg.Write(new byte[chunk]);
            remaining -= chunk;
        }
        jpeg.Write(new byte[] { 0xFF, 0xC0, 0x00, 0x11, 0x08 });
        WriteUInt16BigEndian(jpeg, height);
        WriteUInt16BigEndian(jpeg, width);
        jpeg.Write(new byte[] { 3, 1, 0x22, 0, 2, 0x11, 1, 3, 0x11, 1 });
        jpeg.Write(new byte[] { 0xFF, 0xD9 });
        return jpeg.ToArray();
    }

    public static byte[] Png(int width, int height)
    {
        byte[] png = new byte[33];
        new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(png, 0);
        BinaryPrimitives.WriteUInt32BigEndian(png.AsSpan(8), 13);
        Encoding.ASCII.GetBytes("IHDR").CopyTo(png, 12);
        BinaryPrimitives.WriteUInt32BigEndian(png.AsSpan(16), (uint)width);
        BinaryPrimitives.WriteUInt32BigEndian(png.AsSpan(20), (uint)height);
        return png;
    }

    public static byte[] Gif(int width, int height)
    {
        byte[] gif = new byte[13];
        Encoding.ASCII.GetBytes("GIF89a").CopyTo(gif, 0);
        BinaryPrimitives.WriteUInt16LittleEndian(gif.AsSpan(6), (ushort)width);
        BinaryPrimitives.WriteUInt16LittleEndian(gif.AsSpan(8), (ushort)height);
        return gif;
    }

    // Lossy: frame tag, start code, then 14-bit width and height.
    public static byte[] WebPLossy(int width, int height)
    {
        byte[] webp = WebPHeader("VP8 ");
        webp[23] = 0x9D;
        webp[24] = 0x01;
        webp[25] = 0x2A;
        BinaryPrimitives.WriteUInt16LittleEndian(webp.AsSpan(26), (ushort)width);
        BinaryPrimitives.WriteUInt16LittleEndian(webp.AsSpan(28), (ushort)height);
        return webp;
    }

    // Lossless: signature 0x2F, then width - 1 and height - 1 in 14 bits each.
    public static byte[] WebPLossless(int width, int height)
    {
        byte[] webp = WebPHeader("VP8L");
        webp[20] = 0x2F;
        uint bits = (uint)(width - 1) | ((uint)(height - 1) << 14);
        BinaryPrimitives.WriteUInt32LittleEndian(webp.AsSpan(21), bits);
        return webp;
    }

    // Extended: the canvas width - 1 and height - 1 as 24-bit numbers.
    public static byte[] WebPExtended(int width, int height)
    {
        byte[] webp = WebPHeader("VP8X");
        Write24(webp, 24, width - 1);
        Write24(webp, 27, height - 1);
        return webp;
    }

    public static byte[] Avif()
    {
        byte[] avif = new byte[32];
        BinaryPrimitives.WriteUInt32BigEndian(avif, 28);
        Encoding.ASCII.GetBytes("ftypavif").CopyTo(avif, 4);
        return avif;
    }

    public static byte[] JpegXl()
    {
        byte[] jxl = new byte[32];
        jxl[0] = 0xFF;
        jxl[1] = 0x0A;
        return jxl;
    }

    public static string ComicInfo(string elements, string pages = "")
    {
        return $@"<?xml version=""1.0"" encoding=""utf-8""?>
<ComicInfo xmlns:xsi=""http://www.w3.org/2001/XMLSchema-instance"" xmlns:xsd=""http://www.w3.org/2001/XMLSchema"">
{elements}
<Pages>{pages}</Pages>
</ComicInfo>";
    }

    private static byte[] WebPHeader(string chunk)
    {
        byte[] webp = new byte[40];
        Encoding.ASCII.GetBytes("RIFF").CopyTo(webp, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(webp.AsSpan(4), 32);
        Encoding.ASCII.GetBytes("WEBP").CopyTo(webp, 8);
        Encoding.ASCII.GetBytes(chunk).CopyTo(webp, 12);
        BinaryPrimitives.WriteUInt32LittleEndian(webp.AsSpan(16), 20);
        return webp;
    }

    private static void Write24(byte[] data, int offset, int value)
    {
        data[offset] = (byte)value;
        data[offset + 1] = (byte)(value >> 8);
        data[offset + 2] = (byte)(value >> 16);
    }

    private static void WriteUInt16BigEndian(Stream stream, int value)
    {
        stream.WriteByte((byte)(value >> 8));
        stream.WriteByte((byte)value);
    }
}
