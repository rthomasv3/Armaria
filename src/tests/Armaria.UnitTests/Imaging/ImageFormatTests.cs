using Armaria.Server.Imaging;
using SkiaSharp;
using Xunit;

namespace Armaria.UnitTests.Imaging;

public sealed class ImageFormatTests
{
    [Fact]
    public void RealImages_AreRecognised()
    {
        Assert.Equal(ImageKind.Jpeg, ImageFormat.Identify(TestImages.Encode(10, 10, SKColors.Red, SKEncodedImageFormat.Jpeg)));
        Assert.Equal(ImageKind.Png, ImageFormat.Identify(TestImages.Encode(10, 10, SKColors.Red, SKEncodedImageFormat.Png)));
        Assert.Equal(ImageKind.WebP, ImageFormat.Identify(TestImages.Encode(10, 10, SKColors.Red, SKEncodedImageFormat.Webp)));
    }

    [Theory]
    [InlineData("avif")]
    [InlineData("heic")]
    [InlineData("mif1")]
    public void AvifAndHeic_AreRecognised(string brand)
    {
        byte[] header = new byte[16];
        header[3] = 0x1c;
        System.Text.Encoding.ASCII.GetBytes("ftyp" + brand).CopyTo(header, 4);

        Assert.Equal(ImageKind.AvifOrHeic, ImageFormat.Identify(header));
    }

    [Theory]
    [InlineData("GIF89a......")]
    [InlineData("not an image at all")]
    [InlineData("")]
    public void AnythingElse_IsOther(string text)
    {
        Assert.Equal(ImageKind.Other, ImageFormat.Identify(System.Text.Encoding.ASCII.GetBytes(text)));
    }
}
