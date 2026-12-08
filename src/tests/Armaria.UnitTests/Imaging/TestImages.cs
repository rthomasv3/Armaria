using SkiaSharp;

namespace Armaria.UnitTests.Imaging;

// Images generated in memory with Skia: no fixture files.
public static class TestImages
{
    public static byte[] Encode(int width, int height, SKColor color, SKEncodedImageFormat format, int quality = 90)
    {
        using SKBitmap bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        bitmap.Erase(color);
        using SKData data = bitmap.Encode(format, quality);
        return data.ToArray();
    }

    public static SKBitmap Decode(byte[] image)
    {
        return SKBitmap.Decode(image);
    }

    // A JPEG with an EXIF orientation tag (1-8), the way phone cameras write portrait
    // photos: Skia can't write EXIF, so an APP1 segment is spliced in after SOI.
    public static byte[] JpegWithOrientation(int width, int height, SKColor color, ushort orientation)
    {
        byte[] jpeg = Encode(width, height, color, SKEncodedImageFormat.Jpeg);
        byte[] tiff =
        {
            0x4D, 0x4D, 0x00, 0x2A, 0x00, 0x00, 0x00, 0x08,           // big-endian TIFF, IFD at 8
            0x00, 0x01,                                               // one entry
            0x01, 0x12, 0x00, 0x03, 0x00, 0x00, 0x00, 0x01,           // Orientation, SHORT, count 1
            (byte)(orientation >> 8), (byte)orientation, 0x00, 0x00,
            0x00, 0x00, 0x00, 0x00,                                   // no next IFD
        };
        byte[] exif = { (byte)'E', (byte)'x', (byte)'i', (byte)'f', 0, 0 };
        int length = 2 + exif.Length + tiff.Length;
        byte[] result = new byte[jpeg.Length + 2 + length];
        result[0] = 0xFF;
        result[1] = 0xD8;
        result[2] = 0xFF;
        result[3] = 0xE1;
        result[4] = (byte)(length >> 8);
        result[5] = (byte)length;
        System.Buffer.BlockCopy(exif, 0, result, 6, exif.Length);
        System.Buffer.BlockCopy(tiff, 0, result, 6 + exif.Length, tiff.Length);
        System.Buffer.BlockCopy(jpeg, 2, result, 4 + length, jpeg.Length - 2);
        return result;
    }
}
