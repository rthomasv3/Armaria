using System;
using SkiaSharp;

namespace Armaria.Server.Imaging;

// Turns any cover image Skia can read (JPEG incl. progressive/CMYK, PNG, WebP, GIF, BMP)
// into three JPEGs: full (at most 1600 px tall), 600 px wide and 300 px wide. Never
// upscales; transparency is flattened onto white.
public static class CoverProcessor
{
    public const int MaxFullHeight = 1600;
    public const int MediumWidth = 600;
    public const int SmallWidth = 300;
    public const int JpegQuality = 85;

    // Guards against decompression bombs: a "cover" claiming 30000×30000 isn't decoded.
    private const long MaxSourcePixels = 50_000_000;

    // The full size's pixel size, read from the image header without decoding it (well
    // under a millisecond). Null when Skia can't open the image (AVIF, HEIC, not an image)
    // or it's over the pixel limit. A header can still hide a corrupt body: Process finds that.
    public static (int Width, int Height)? ReadFullSize(byte[] image)
    {
        (int Width, int Height)? size = null;
        using SKData data = image == null || image.Length == 0 ? null : SKData.CreateCopy(image);
        using SKCodec codec = data == null ? null : SKCodec.Create(data);
        if (codec != null && codec.Info.Width > 0 && codec.Info.Height > 0
            && (long)codec.Info.Width * codec.Info.Height <= MaxSourcePixels)
        {
            // A phone photo stored sideways (EXIF orientation 5-8) is shown upright, so its
            // width and height swap.
            bool turned = IsTurned(codec.EncodedOrigin);
            int width = turned ? codec.Info.Height : codec.Info.Width;
            int height = turned ? codec.Info.Width : codec.Info.Height;
            size = Fit(width, height, width, MaxFullHeight);
        }
        return size;
    }

    // Null when the bytes aren't an image Skia can decode (corrupt, AVIF, HEIC...).
    public static ProcessedCover Process(byte[] image)
    {
        ProcessedCover cover = null;
        (byte[] pixels, int width, int height)? source = Decode(image);
        if (source != null)
        {
            (byte[] pixels, int width, int height) = source.Value;
            FlattenOntoWhite(pixels);

            (int fullWidth, int fullHeight) = Fit(width, height, width, MaxFullHeight);
            cover = new ProcessedCover
            {
                Width = fullWidth,
                Height = fullHeight,
                Full = ResizeToJpeg(pixels, width, height, fullWidth, fullHeight),
            };
            (int mediumWidth, int mediumHeight) = Fit(width, height, MediumWidth, int.MaxValue);
            cover.Medium = ResizeToJpeg(pixels, width, height, mediumWidth, mediumHeight);
            (int smallWidth, int smallHeight) = Fit(width, height, SmallWidth, int.MaxValue);
            cover.Small = ResizeToJpeg(pixels, width, height, smallWidth, smallHeight);
        }
        return cover;
    }

    // Only the 300 px wide JPEG, with its pixel size: a preview of a cover that isn't stored
    // (an upload's, before it's added). Null when the bytes aren't an image Skia can decode.
    public static (byte[] Jpeg, int Width, int Height)? ProcessSmall(byte[] image)
    {
        (byte[], int, int)? small = null;
        (byte[] pixels, int width, int height)? source = image == null || image.Length == 0 ? null : Decode(image);
        if (source != null)
        {
            (byte[] pixels, int width, int height) = source.Value;
            FlattenOntoWhite(pixels);
            (int smallWidth, int smallHeight) = Fit(width, height, SmallWidth, int.MaxValue);
            small = (ResizeToJpeg(pixels, width, height, smallWidth, smallHeight), smallWidth, smallHeight);
        }
        return small;
    }

    // Unpremultiplied RGBA pixels, turned upright by the image's EXIF orientation, or null.
    private static (byte[] Pixels, int Width, int Height)? Decode(byte[] image)
    {
        (byte[], int, int)? decoded = null;
        using SKData data = SKData.CreateCopy(image);
        using SKCodec codec = data == null ? null : SKCodec.Create(data);
        if (codec != null && codec.Info.Width > 0 && codec.Info.Height > 0
            && (long)codec.Info.Width * codec.Info.Height <= MaxSourcePixels)
        {
            SKImageInfo info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
            using SKBitmap bitmap = new SKBitmap(info);
            SKCodecResult result = codec.GetPixels(info, bitmap.GetPixels());
            // IncompleteInput still yields a usable (partly grey) image; anything else is a failure.
            if (result == SKCodecResult.Success || result == SKCodecResult.IncompleteInput)
            {
                decoded = Orient(bitmap.Bytes, info.Width, info.Height, codec.EncodedOrigin);
            }
        }
        return decoded;
    }

    // EXIF orientations 5-8 store the picture turned a quarter, so the upright image's width
    // and height are swapped.
    private static bool IsTurned(SKEncodedOrigin origin)
    {
        return origin == SKEncodedOrigin.LeftTop || origin == SKEncodedOrigin.RightTop
            || origin == SKEncodedOrigin.RightBottom || origin == SKEncodedOrigin.LeftBottom;
    }

    // Remaps the stored pixels so the picture is the right way up. For each upright pixel
    // (x, y) it reads the stored pixel the orientation says belongs there.
    public static (byte[] Pixels, int Width, int Height) Orient(byte[] rgba, int width, int height, SKEncodedOrigin origin)
    {
        (byte[], int, int) result = (rgba, width, height);
        if (origin != SKEncodedOrigin.TopLeft && origin != SKEncodedOrigin.Default)
        {
            bool turned = IsTurned(origin);
            int outWidth = turned ? height : width;
            int outHeight = turned ? width : height;
            byte[] output = new byte[rgba.Length];
            for (int y = 0; y < outHeight; y++)
            {
                for (int x = 0; x < outWidth; x++)
                {
                    (int sx, int sy) = origin switch
                    {
                        SKEncodedOrigin.TopRight => (width - 1 - x, y),
                        SKEncodedOrigin.BottomRight => (width - 1 - x, height - 1 - y),
                        SKEncodedOrigin.BottomLeft => (x, height - 1 - y),
                        SKEncodedOrigin.LeftTop => (y, x),
                        SKEncodedOrigin.RightTop => (y, height - 1 - x),
                        SKEncodedOrigin.RightBottom => (width - 1 - y, height - 1 - x),
                        _ => (width - 1 - y, x),   // LeftBottom
                    };
                    Buffer.BlockCopy(rgba, (sy * width + sx) * 4, output, (y * outWidth + x) * 4, 4);
                }
            }
            result = (output, outWidth, outHeight);
        }
        return result;
    }

    // JPEG has no alpha: composite transparent pixels onto white, the way a page shows them.
    private static void FlattenOntoWhite(byte[] rgba)
    {
        for (int i = 0; i < rgba.Length; i += 4)
        {
            int alpha = rgba[i + 3];
            if (alpha != 255)
            {
                for (int c = 0; c < 3; c++)
                {
                    rgba[i + c] = (byte)((rgba[i + c] * alpha + 255 * (255 - alpha) + 127) / 255);
                }
                rgba[i + 3] = 255;
            }
        }
    }

    // The largest size within maxWidth × maxHeight keeping the aspect ratio; never larger
    // than the source.
    public static (int Width, int Height) Fit(int width, int height, int maxWidth, int maxHeight)
    {
        double scale = Math.Min(1.0, Math.Min((double)maxWidth / width, (double)maxHeight / height));
        return (Math.Max(1, (int)Math.Round(width * scale)), Math.Max(1, (int)Math.Round(height * scale)));
    }

    private static byte[] ResizeToJpeg(byte[] rgba, int width, int height, int targetWidth, int targetHeight)
    {
        byte[] resized = targetWidth == width && targetHeight == height
            ? rgba
            : AreaResize.Resize(rgba, width, height, targetWidth, targetHeight, 4);
        using SKBitmap bitmap = new SKBitmap(new SKImageInfo(targetWidth, targetHeight, SKColorType.Rgba8888, SKAlphaType.Opaque));
        System.Runtime.InteropServices.Marshal.Copy(resized, 0, bitmap.GetPixels(), resized.Length);
        using SKData jpeg = bitmap.Encode(SKEncodedImageFormat.Jpeg, JpegQuality);
        return jpeg.ToArray();
    }
}
