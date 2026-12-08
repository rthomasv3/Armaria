using System;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace Armaria.Server.Imaging;

// Shrinks a comic page for the reader: area-averaged
// like covers, upright by EXIF orientation like the browser shows the original, encoded as
// WebP (no ringing around line art, smaller than JPEG; keeps transparency), or as JPEG for
// OPDS page streaming (its spec allows only JPEG, PNG and GIF). Never upscales.
public static class PageResizer
{
    public const int WebPQuality = 85;
    public const int JpegQuality = 85;

    // Guards against decompression bombs, as for covers.
    private const long MaxSourcePixels = 50_000_000;

    // Null when the page is already no wider than `width` (send the original), or Skia
    // can't decode it.
    public static byte[] ToWebP(byte[] image, int width)
    {
        byte[] webp = null;
        Decoded page = Decode(image);
        if (page != null && page.Width > width)
        {
            (byte[] pixels, int height) = Shrink(page, width);
            webp = Encode(pixels, width, height, page.Opaque ? SKAlphaType.Opaque : SKAlphaType.Premul, SKEncodedImageFormat.Webp);
        }
        return webp;
    }

    // As JPEG (OPDS page streaming allows only JPEG, PNG and GIF): shrunk to `width` when
    // it's wider, else at its own size; transparency flattened onto white. Null when Skia
    // can't decode it.
    public static byte[] ToJpeg(byte[] image, int? width)
    {
        byte[] jpeg = null;
        Decoded page = Decode(image);
        if (page != null)
        {
            (byte[] pixels, int outWidth, int outHeight) = (page.Pixels, page.Width, page.Height);
            if (width != null && page.Width > width.Value)
            {
                (pixels, outHeight) = Shrink(page, width.Value);
                outWidth = width.Value;
            }
            if (!page.Opaque)
            {
                OntoWhite(pixels);
            }
            jpeg = Encode(pixels, outWidth, outHeight, SKAlphaType.Opaque, SKEncodedImageFormat.Jpeg);
        }
        return jpeg;
    }

    private sealed class Decoded
    {
        public byte[] Pixels { get; init; }
        public int Width { get; init; }
        public int Height { get; init; }
        public bool Opaque { get; init; }
    }

    // Upright RGBA, premultiplied, so averaging never bleeds a transparent pixel's color into
    // its neighbours.
    private static Decoded Decode(byte[] image)
    {
        Decoded decoded = null;
        using SKData data = image == null || image.Length == 0 ? null : SKData.CreateCopy(image);
        using SKCodec codec = data == null ? null : SKCodec.Create(data);
        if (codec != null && codec.Info.Width > 0 && codec.Info.Height > 0
            && (long)codec.Info.Width * codec.Info.Height <= MaxSourcePixels)
        {
            SKImageInfo info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
            using SKBitmap bitmap = new SKBitmap(info);
            SKCodecResult result = codec.GetPixels(info, bitmap.GetPixels());
            if (result == SKCodecResult.Success || result == SKCodecResult.IncompleteInput)
            {
                (byte[] pixels, int width, int height) = CoverProcessor.Orient(bitmap.Bytes, info.Width, info.Height, codec.EncodedOrigin);
                decoded = new Decoded { Pixels = pixels, Width = width, Height = height, Opaque = codec.Info.AlphaType == SKAlphaType.Opaque };
            }
        }
        return decoded;
    }

    private static (byte[] Pixels, int Height) Shrink(Decoded page, int width)
    {
        int height = Math.Max(1, (int)Math.Round((double)page.Height * width / page.Width));
        return (AreaResize.Resize(page.Pixels, page.Width, page.Height, width, height, 4), height);
    }

    // Premultiplied over white: each channel gains what the alpha leaves uncovered.
    private static void OntoWhite(byte[] rgba)
    {
        for (int i = 0; i < rgba.Length; i += 4)
        {
            int uncovered = 255 - rgba[i + 3];
            rgba[i] = (byte)Math.Min(255, rgba[i] + uncovered);
            rgba[i + 1] = (byte)Math.Min(255, rgba[i + 1] + uncovered);
            rgba[i + 2] = (byte)Math.Min(255, rgba[i + 2] + uncovered);
            rgba[i + 3] = 255;
        }
    }

    private static byte[] Encode(byte[] rgba, int width, int height, SKAlphaType alpha, SKEncodedImageFormat format)
    {
        SKImageInfo info = new SKImageInfo(width, height, SKColorType.Rgba8888, alpha);
        using SKBitmap bitmap = new SKBitmap(info);
        Marshal.Copy(rgba, 0, bitmap.GetPixels(), rgba.Length);
        using SKData encoded = bitmap.Encode(format, format == SKEncodedImageFormat.Jpeg ? JpegQuality : WebPQuality);
        return encoded.ToArray();
    }
}
