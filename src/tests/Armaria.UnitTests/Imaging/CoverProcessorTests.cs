using Armaria.Server.Imaging;
using SkiaSharp;
using Xunit;

namespace Armaria.UnitTests.Imaging;

public sealed class CoverProcessorTests
{
    [Fact]
    public void LargeCover_ThreeSizes()
    {
        byte[] jpeg = TestImages.Encode(2000, 3000, SKColors.SteelBlue, SKEncodedImageFormat.Jpeg);

        ProcessedCover cover = CoverProcessor.Process(jpeg);

        AssertJpeg(cover.Full, 1067, 1600);
        AssertJpeg(cover.Medium, 600, 900);
        AssertJpeg(cover.Small, 300, 450);
        Assert.Equal(1067, cover.Width);
        Assert.Equal(1600, cover.Height);
    }

    [Fact]
    public void ProcessSmall_MakesOnlyTheSmallSize()
    {
        (byte[] Jpeg, int Width, int Height)? small = CoverProcessor.ProcessSmall(TestImages.Encode(2000, 3000, SKColors.SteelBlue, SKEncodedImageFormat.Png));

        Assert.Equal((300, 450), (small.Value.Width, small.Value.Height));
        AssertJpeg(small.Value.Jpeg, 300, 450);
        Assert.Equal(100, CoverProcessor.ProcessSmall(TestImages.Encode(100, 150, SKColors.SteelBlue, SKEncodedImageFormat.Jpeg)).Value.Width);
        Assert.Null(CoverProcessor.ProcessSmall(new byte[] { 1, 2, 3 }));
        Assert.Null(CoverProcessor.ProcessSmall(new byte[0]));
        Assert.Null(CoverProcessor.ProcessSmall(null));
    }

    [Fact]
    public void SmallCover_IsNeverUpscaled()
    {
        byte[] jpeg = TestImages.Encode(265, 400, SKColors.DarkGreen, SKEncodedImageFormat.Jpeg);

        ProcessedCover cover = CoverProcessor.Process(jpeg);

        AssertJpeg(cover.Full, 265, 400);
        AssertJpeg(cover.Medium, 265, 400);
        AssertJpeg(cover.Small, 265, 400);
    }

    [Theory]
    [InlineData(SKEncodedImageFormat.Png)]
    [InlineData(SKEncodedImageFormat.Webp)]
    public void OtherFormats_BecomeJpeg(SKEncodedImageFormat format)
    {
        byte[] image = TestImages.Encode(800, 1200, SKColors.Orange, format, 100);

        ProcessedCover cover = CoverProcessor.Process(image);

        AssertJpeg(cover.Small, 300, 450);
    }

    [Fact]
    public void Transparency_IsFlattenedOntoWhite()
    {
        byte[] png = TestImages.Encode(400, 600, SKColors.Transparent, SKEncodedImageFormat.Png);

        ProcessedCover cover = CoverProcessor.Process(png);

        using SKBitmap small = TestImages.Decode(cover.Small);
        SKColor pixel = small.GetPixel(150, 225);
        Assert.InRange(pixel.Red, 250, 255);
        Assert.InRange(pixel.Green, 250, 255);
        Assert.InRange(pixel.Blue, 250, 255);
    }

    [Fact]
    public void ColoursSurviveTheRoundTrip()
    {
        byte[] jpeg = TestImages.Encode(900, 1200, new SKColor(200, 40, 40), SKEncodedImageFormat.Jpeg, 100);

        using SKBitmap small = TestImages.Decode(CoverProcessor.Process(jpeg).Small);

        SKColor pixel = small.GetPixel(150, 200);
        Assert.InRange(pixel.Red, 190, 210);
        Assert.InRange(pixel.Green, 30, 50);
        Assert.InRange(pixel.Blue, 30, 50);
    }

    [Theory]
    [InlineData(new byte[0])]
    [InlineData(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 })]
    [InlineData(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0, 0 })]   // truncated JPEG
    public void NotAnImage_IsNull(byte[] data)
    {
        Assert.Null(CoverProcessor.Process(data));
    }

    [Theory]
    [InlineData(2000, 3000, 2000, 1600, 1067, 1600)]
    [InlineData(2000, 3000, 600, int.MaxValue, 600, 900)]
    [InlineData(100, 150, 600, int.MaxValue, 100, 150)]
    [InlineData(3000, 10, 300, int.MaxValue, 300, 1)]
    public void Fit(int width, int height, int maxWidth, int maxHeight, int expectedWidth, int expectedHeight)
    {
        Assert.Equal((expectedWidth, expectedHeight), CoverProcessor.Fit(width, height, maxWidth, maxHeight));
    }

    [Theory]
    [InlineData((ushort)6)]   // phone portrait: stored landscape, "rotate 90° clockwise"
    [InlineData((ushort)8)]
    [InlineData((ushort)5)]
    [InlineData((ushort)7)]
    public void ExifQuarterTurns_AreShownUpright(ushort orientation)
    {
        byte[] photo = TestImages.JpegWithOrientation(1200, 900, SKColors.SteelBlue, orientation);

        Assert.Equal((900, 1200), CoverProcessor.ReadFullSize(photo));
        ProcessedCover cover = CoverProcessor.Process(photo);
        AssertJpeg(cover.Full, 900, 1200);
        AssertJpeg(cover.Medium, 600, 800);
    }

    [Theory]
    [InlineData((ushort)1)]
    [InlineData((ushort)3)]
    public void ExifUprightOrUpsideDown_KeepsItsShape(ushort orientation)
    {
        byte[] photo = TestImages.JpegWithOrientation(1200, 900, SKColors.SteelBlue, orientation);

        Assert.Equal((1200, 900), CoverProcessor.ReadFullSize(photo));
    }

    // A 3×2 image of numbered pixels: each orientation must put the right one at each place.
    // Stored:   0 1 2
    //           3 4 5
    [Theory]
    [InlineData(SKEncodedOrigin.TopLeft, 3, 2, new byte[] { 0, 1, 2, 3, 4, 5 })]
    [InlineData(SKEncodedOrigin.TopRight, 3, 2, new byte[] { 2, 1, 0, 5, 4, 3 })]
    [InlineData(SKEncodedOrigin.BottomRight, 3, 2, new byte[] { 5, 4, 3, 2, 1, 0 })]
    [InlineData(SKEncodedOrigin.BottomLeft, 3, 2, new byte[] { 3, 4, 5, 0, 1, 2 })]
    [InlineData(SKEncodedOrigin.LeftTop, 2, 3, new byte[] { 0, 3, 1, 4, 2, 5 })]
    [InlineData(SKEncodedOrigin.RightTop, 2, 3, new byte[] { 3, 0, 4, 1, 5, 2 })]
    [InlineData(SKEncodedOrigin.RightBottom, 2, 3, new byte[] { 5, 2, 4, 1, 3, 0 })]
    [InlineData(SKEncodedOrigin.LeftBottom, 2, 3, new byte[] { 2, 5, 1, 4, 0, 3 })]
    public void Orient_RemapsEveryPixel(SKEncodedOrigin origin, int width, int height, byte[] expected)
    {
        byte[] rgba = new byte[6 * 4];
        for (int i = 0; i < 6; i++)
        {
            rgba[i * 4] = (byte)i;
        }

        (byte[] pixels, int outWidth, int outHeight) = CoverProcessor.Orient(rgba, 3, 2, origin);

        Assert.Equal((width, height), (outWidth, outHeight));
        byte[] order = new byte[6];
        for (int i = 0; i < 6; i++)
        {
            order[i] = pixels[i * 4];
        }
        Assert.Equal(expected, order);
    }

    private static void AssertJpeg(byte[] data, int width, int height)
    {
        Assert.Equal(new byte[] { 0xFF, 0xD8, 0xFF }, data[..3]);
        using SKBitmap bitmap = TestImages.Decode(data);
        Assert.Equal(width, bitmap.Width);
        Assert.Equal(height, bitmap.Height);
    }
}
