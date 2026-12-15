using System;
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
        using Decoded page = Decode(image);
        if (page != null && page.Width > width)
        {
            using SKBitmap small = Shrink(page, width, page.Opaque ? SKAlphaType.Opaque : SKAlphaType.Premul);
            webp = Encode(small, SKEncodedImageFormat.Webp);
        }
        return webp;
    }

    // As JPEG (OPDS page streaming allows only JPEG, PNG and GIF): shrunk to `width` when
    // it's wider, else at its own size; transparency flattened onto white. Null when Skia
    // can't decode it.
    public static byte[] ToJpeg(byte[] image, int? width)
    {
        byte[] jpeg = null;
        using Decoded page = Decode(image);
        if (page != null)
        {
            using SKBitmap output = width != null && page.Width > width.Value
                ? Shrink(page, width.Value, SKAlphaType.Opaque)
                : Copy(page);
            if (!page.Opaque)
            {
                OntoWhite(output.GetPixelSpan());
            }
            jpeg = Encode(output, SKEncodedImageFormat.Jpeg);
        }
        return jpeg;
    }

    // A decoded page: upright RGBA, premultiplied, so averaging never bleeds a transparent
    // pixel's color into its neighbours. The pixels stay in Skia's own memory and are read
    // from there (a copy of a page is tens of megabytes); only a page stored turned (EXIF
    // orientation, which comics hardly ever use) gets an upright copy of its own.
    private sealed class Decoded : IDisposable
    {
        private readonly SKBitmap _bitmap;
        private readonly byte[] _turned;

        public Decoded(SKBitmap bitmap, byte[] turned, int width, int height, bool opaque)
        {
            _bitmap = bitmap;
            _turned = turned;
            Width = width;
            Height = height;
            Opaque = opaque;
        }

        public int Width { get; }
        public int Height { get; }
        public bool Opaque { get; }
        public ReadOnlySpan<byte> Pixels => _turned ?? _bitmap.GetPixelSpan();

        public void Dispose()
        {
            _bitmap?.Dispose();
        }
    }

    private static Decoded Decode(byte[] image)
    {
        Decoded decoded = null;
        using SKData data = image == null || image.Length == 0 ? null : SKData.CreateCopy(image);
        using SKCodec codec = data == null ? null : SKCodec.Create(data);
        if (codec != null && codec.Info.Width > 0 && codec.Info.Height > 0
            && (long)codec.Info.Width * codec.Info.Height <= MaxSourcePixels)
        {
            SKImageInfo info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
            SKBitmap bitmap = new SKBitmap(info);
            SKCodecResult result = codec.GetPixels(info, bitmap.GetPixels());
            bool opaque = codec.Info.AlphaType == SKAlphaType.Opaque;
            bool read = result == SKCodecResult.Success || result == SKCodecResult.IncompleteInput;
            if (read && (codec.EncodedOrigin == SKEncodedOrigin.TopLeft || codec.EncodedOrigin == SKEncodedOrigin.Default))
            {
                decoded = new Decoded(bitmap, null, info.Width, info.Height, opaque);
            }
            else
            {
                if (read)
                {
                    (byte[] pixels, int width, int height) = CoverProcessor.Orient(bitmap.Bytes, info.Width, info.Height, codec.EncodedOrigin);
                    decoded = new Decoded(null, pixels, width, height, opaque);
                }
                bitmap.Dispose();
            }
        }
        return decoded;
    }

    // The page `width` wide, in a bitmap ready to encode.
    private static SKBitmap Shrink(Decoded page, int width, SKAlphaType alpha)
    {
        int height = Math.Max(1, (int)Math.Round((double)page.Height * width / page.Width));
        SKBitmap small = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, alpha));
        AreaResize.Resize(page.Pixels, page.Width, page.Height, small.GetPixelSpan(), width, height, 4);
        return small;
    }

    // The page at its own size, in a bitmap ready to encode as JPEG.
    private static SKBitmap Copy(Decoded page)
    {
        SKBitmap copy = new SKBitmap(new SKImageInfo(page.Width, page.Height, SKColorType.Rgba8888, SKAlphaType.Opaque));
        page.Pixels.CopyTo(copy.GetPixelSpan());
        return copy;
    }

    // Premultiplied over white: each channel gains what the alpha leaves uncovered.
    private static void OntoWhite(Span<byte> rgba)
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

    private static byte[] Encode(SKBitmap bitmap, SKEncodedImageFormat format)
    {
        using SKData encoded = bitmap.Encode(format, format == SKEncodedImageFormat.Jpeg ? JpegQuality : WebPQuality);
        return encoded.ToArray();
    }
}
