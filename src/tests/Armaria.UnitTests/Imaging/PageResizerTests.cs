using Armaria.Server.Imaging;
using SkiaSharp;
using Xunit;

namespace Armaria.UnitTests.Imaging;

public sealed class PageResizerTests
{
    [Theory]
    [InlineData(SKEncodedImageFormat.Jpeg)]
    [InlineData(SKEncodedImageFormat.Png)]
    [InlineData(SKEncodedImageFormat.Webp)]
    public void WidePage_IsShrunkToWebP_KeepingItsShape(SKEncodedImageFormat format)
    {
        byte[] page = TestImages.Encode(1000, 1500, SKColors.SteelBlue, format);

        byte[] webp = PageResizer.ToWebP(page, 320);

        using SKCodec codec = SKCodec.Create(new SKMemoryStream(webp));
        Assert.Equal(SKEncodedImageFormat.Webp, codec.EncodedFormat);
        Assert.Equal(320, codec.Info.Width);
        Assert.Equal(480, codec.Info.Height);
    }

    [Theory]
    [InlineData(1000)]
    [InlineData(1280)]
    public void PageNoWiderThanAsked_IsNull(int width)
    {
        byte[] page = TestImages.Encode(1000, 1500, SKColors.SteelBlue, SKEncodedImageFormat.Png);

        Assert.Null(PageResizer.ToWebP(page, width));
    }

    [Fact]
    public void Colours_SurviveTheRoundTrip()
    {
        byte[] page = TestImages.Encode(800, 1200, new SKColor(200, 40, 60), SKEncodedImageFormat.Png);

        using SKBitmap shrunk = TestImages.Decode(PageResizer.ToWebP(page, 320));

        SKColor middle = shrunk.GetPixel(160, 240);
        Assert.InRange(middle.Red, 190, 210);
        Assert.InRange(middle.Green, 30, 50);
        Assert.InRange(middle.Blue, 50, 70);
    }

    [Fact]
    public void Transparency_IsKept()
    {
        byte[] page = TestImages.Encode(800, 1200, SKColors.Transparent, SKEncodedImageFormat.Png);

        using SKBitmap shrunk = TestImages.Decode(PageResizer.ToWebP(page, 320));

        Assert.Equal(0, shrunk.GetPixel(10, 10).Alpha);
    }

    // The browser turns an original upright by its EXIF tag, so a shrunk page must match.
    [Fact]
    public void ExifQuarterTurn_IsShownUpright()
    {
        byte[] page = TestImages.JpegWithOrientation(1500, 1000, SKColors.Gray, 6);

        using SKBitmap shrunk = TestImages.Decode(PageResizer.ToWebP(page, 320));

        Assert.Equal(320, shrunk.Width);
        Assert.Equal(480, shrunk.Height);
    }

    [Theory]
    [InlineData(new byte[0])]
    [InlineData(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12 })]
    public void NotAnImage_IsNull(byte[] data)
    {
        Assert.Null(PageResizer.ToWebP(data, 320));
    }

    [Fact]
    public void ToJpeg_ShrinksAWidePage_KeepingItsShape()
    {
        byte[] page = TestImages.Encode(1000, 1500, SKColors.SteelBlue, SKEncodedImageFormat.Png);

        byte[] jpeg = PageResizer.ToJpeg(page, 320);

        using SKCodec codec = SKCodec.Create(new SKMemoryStream(jpeg));
        Assert.Equal(SKEncodedImageFormat.Jpeg, codec.EncodedFormat);
        Assert.Equal((320, 480), (codec.Info.Width, codec.Info.Height));
    }

    // A page the reader can't be sent as it is (a WebP original) goes out at its own size.
    [Theory]
    [InlineData(null)]
    [InlineData(1280)]
    public void ToJpeg_NoNarrowerWidth_KeepsItsSize(int? width)
    {
        byte[] page = TestImages.Encode(1000, 1500, SKColors.SteelBlue, SKEncodedImageFormat.Webp);

        using SKBitmap jpeg = TestImages.Decode(PageResizer.ToJpeg(page, width));

        Assert.Equal((1000, 1500), (jpeg.Width, jpeg.Height));
    }

    // JPEG has no transparency: what was see-through is white, as on paper.
    [Fact]
    public void ToJpeg_FlattensTransparencyOntoWhite()
    {
        byte[] page = TestImages.Encode(800, 1200, SKColors.Transparent, SKEncodedImageFormat.Png);

        using SKBitmap jpeg = TestImages.Decode(PageResizer.ToJpeg(page, 320));

        SKColor pixel = jpeg.GetPixel(10, 10);
        Assert.True(pixel.Red > 245 && pixel.Green > 245 && pixel.Blue > 245, pixel.ToString());
    }

    [Fact]
    public void ToJpeg_NotAnImage_IsNull()
    {
        Assert.Null(PageResizer.ToJpeg(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12 }, 320));
    }
}
