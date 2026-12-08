using System;
using System.Buffers.Binary;
using System.IO;

namespace Armaria.Server.Formats.Cbz;

// What a CBZ entry is, from its first bytes (never its name), and a page's pixel size read
// from its header without decoding it.
public enum PageKind
{
    // Not an image (ComicInfo.xml, .txt, .nfo, Thumbs.db...): ignored.
    NotImage,
    Jpeg,
    Png,
    WebP,
    Gif,
    // Images browsers or SkiaSharp can't all handle: a CBZ with any of these is Unsupported.
    AvifOrHeic,
    JpegXl,
    Bmp,
    Tiff,
}

public static class PageImage
{
    // Enough for every header but JPEG's, whose size can come after large EXIF / ICC blocks;
    // ReadSize walks those segment by segment.
    public const int SniffBytes = 32;

    public static PageKind Identify(ReadOnlySpan<byte> head)
    {
        PageKind kind = PageKind.NotImage;
        if (head.Length >= 3 && head[0] == 0xFF && head[1] == 0xD8 && head[2] == 0xFF)
        {
            kind = PageKind.Jpeg;
        }
        else if (head.StartsWith(new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A }))
        {
            kind = PageKind.Png;
        }
        else if (head.Length >= 12 && head.StartsWith("RIFF"u8) && head.Slice(8, 4).SequenceEqual("WEBP"u8))
        {
            kind = PageKind.WebP;
        }
        else if (head.StartsWith("GIF87a"u8) || head.StartsWith("GIF89a"u8))
        {
            kind = PageKind.Gif;
        }
        else if (head.Length >= 12 && head.Slice(4, 4).SequenceEqual("ftyp"u8) && IsHeifBrand(head.Slice(8, 4)))
        {
            kind = PageKind.AvifOrHeic;
        }
        else if (head.StartsWith(new byte[] { 0xFF, 0x0A })
            || head.StartsWith(new byte[] { 0, 0, 0, 0x0C, (byte)'J', (byte)'X', (byte)'L', (byte)' ', 0x0D, 0x0A, 0x87, 0x0A }))
        {
            kind = PageKind.JpegXl;
        }
        else if (head.Length >= 14 && head.StartsWith("BM"u8) && BinaryPrimitives.ReadUInt32LittleEndian(head.Slice(6, 4)) == 0)
        {
            // "BM", then the file size, then two reserved zero words: a Windows bitmap.
            kind = PageKind.Bmp;
        }
        else if (head.StartsWith("II*\0"u8) || head.StartsWith("MM\0*"u8))
        {
            kind = PageKind.Tiff;
        }
        return kind;
    }

    public static bool IsPage(PageKind kind)
    {
        return kind == PageKind.Jpeg || kind == PageKind.Png || kind == PageKind.WebP || kind == PageKind.Gif;
    }

    // For the reason given when a CBZ holds pages we can't show: "pages in AVIF aren't supported".
    public static string Name(PageKind kind)
    {
        return kind switch
        {
            PageKind.AvifOrHeic => "AVIF or HEIC",
            PageKind.JpegXl => "JPEG XL",
            PageKind.Bmp => "BMP",
            PageKind.Tiff => "TIFF",
            _ => kind.ToString(),
        };
    }

    // The page's pixel size. `head` is the entry's first SniffBytes (or fewer, for a tiny
    // entry), `rest` continues right after them (JPEG only). Null when the header is cut short
    // or makes no sense.
    public static (int Width, int Height)? ReadSize(PageKind kind, ReadOnlySpan<byte> head, Stream rest)
    {
        (int Width, int Height)? size = kind switch
        {
            PageKind.Png => PngSize(head),
            PageKind.Gif => GifSize(head),
            PageKind.WebP => WebPSize(head),
            PageKind.Jpeg => JpegSize(head, rest),
            _ => null,
        };
        return size != null && size.Value.Width > 0 && size.Value.Height > 0 ? size : null;
    }

    private static bool IsHeifBrand(ReadOnlySpan<byte> brand)
    {
        string text = System.Text.Encoding.ASCII.GetString(brand);
        return text == "avif" || text == "avis" || text == "heic" || text == "heix" || text == "hevc"
            || text == "hevx" || text == "heim" || text == "heis" || text == "mif1" || text == "msf1";
    }

    // Signature (8), then the IHDR chunk: length (4), "IHDR" (4), width (4), height (4).
    private static (int, int)? PngSize(ReadOnlySpan<byte> head)
    {
        (int, int)? size = null;
        if (head.Length >= 24 && head.Slice(12, 4).SequenceEqual("IHDR"u8))
        {
            size = ((int)BinaryPrimitives.ReadUInt32BigEndian(head.Slice(16, 4)), (int)BinaryPrimitives.ReadUInt32BigEndian(head.Slice(20, 4)));
        }
        return size;
    }

    // "GIF89a", then the logical screen's width and height (little-endian 16-bit).
    private static (int, int)? GifSize(ReadOnlySpan<byte> head)
    {
        (int, int)? size = null;
        if (head.Length >= 10)
        {
            size = (BinaryPrimitives.ReadUInt16LittleEndian(head.Slice(6, 2)), BinaryPrimitives.ReadUInt16LittleEndian(head.Slice(8, 2)));
        }
        return size;
    }

    // RIFF header (12), then the first chunk: "VP8 " (lossy), "VP8L" (lossless) or "VP8X"
    // (extended, which carries the canvas size).
    private static (int, int)? WebPSize(ReadOnlySpan<byte> head)
    {
        (int, int)? size = null;
        if (head.Length >= 30)
        {
            ReadOnlySpan<byte> chunk = head.Slice(12, 4);
            if (chunk.SequenceEqual("VP8 "u8) && head[23] == 0x9D && head[24] == 0x01 && head[25] == 0x2A)
            {
                size = (BinaryPrimitives.ReadUInt16LittleEndian(head.Slice(26, 2)) & 0x3FFF,
                    BinaryPrimitives.ReadUInt16LittleEndian(head.Slice(28, 2)) & 0x3FFF);
            }
            else if (chunk.SequenceEqual("VP8L"u8) && head[20] == 0x2F)
            {
                uint bits = BinaryPrimitives.ReadUInt32LittleEndian(head.Slice(21, 4));
                size = ((int)(bits & 0x3FFF) + 1, (int)((bits >> 14) & 0x3FFF) + 1);
            }
            else if (chunk.SequenceEqual("VP8X"u8))
            {
                size = (Read24(head.Slice(24, 3)) + 1, Read24(head.Slice(27, 3)) + 1);
            }
        }
        return size;
    }

    private static int Read24(ReadOnlySpan<byte> bytes)
    {
        return bytes[0] | (bytes[1] << 8) | (bytes[2] << 16);
    }

    // Walks the segments after SOI until a start-of-frame marker, which holds the size.
    // Segments are skipped by reading through them, since a deflated zip entry can't seek.
    private static (int, int)? JpegSize(ReadOnlySpan<byte> head, Stream rest)
    {
        (int, int)? size = null;
        SegmentReader reader = new SegmentReader(head.Slice(2).ToArray(), rest);
        bool done = false;
        while (!done)
        {
            int marker = reader.NextMarker();
            if (marker < 0 || marker == 0xD9 || marker == 0xDA)
            {
                // End of data, end of image or start of scan: no frame header before it.
                done = true;
            }
            else if (marker == 0x01 || (marker >= 0xD0 && marker <= 0xD8))
            {
                // Markers without a length.
            }
            else
            {
                int length = reader.ReadUInt16();
                if (length < 2)
                {
                    done = true;
                }
                else if (marker >= 0xC0 && marker <= 0xCF && marker != 0xC4 && marker != 0xC8 && marker != 0xCC)
                {
                    // SOFn: precision (1), height (2), width (2).
                    int precision = reader.ReadByte();
                    int height = reader.ReadUInt16();
                    int width = reader.ReadUInt16();
                    if (precision >= 0 && height >= 0 && width >= 0)
                    {
                        size = (width, height);
                    }
                    done = true;
                }
                else if (!reader.Skip(length - 2))
                {
                    done = true;
                }
            }
        }
        return size;
    }

    // Reads the bytes already sniffed, then the rest of the entry's stream.
    private sealed class SegmentReader
    {
        private readonly byte[] _head;
        private readonly Stream _rest;
        private int _position;

        public SegmentReader(byte[] head, Stream rest)
        {
            _head = head;
            _rest = rest;
        }

        public int ReadByte()
        {
            int value;
            if (_position < _head.Length)
            {
                value = _head[_position];
                _position++;
            }
            else
            {
                value = _rest == null ? -1 : _rest.ReadByte();
            }
            return value;
        }

        public int ReadUInt16()
        {
            int high = ReadByte();
            int low = ReadByte();
            return high < 0 || low < 0 ? -1 : (high << 8) | low;
        }

        // The next marker's code, skipping fill bytes (0xFF runs); -1 at the end or when the
        // data isn't at a marker.
        public int NextMarker()
        {
            int marker = -1;
            int value = ReadByte();
            if (value == 0xFF)
            {
                do
                {
                    value = ReadByte();
                }
                while (value == 0xFF);
                marker = value;
            }
            return marker;
        }

        public bool Skip(int count)
        {
            bool ok = true;
            for (int i = 0; ok && i < count; i++)
            {
                ok = ReadByte() >= 0;
            }
            return ok;
        }
    }
}
