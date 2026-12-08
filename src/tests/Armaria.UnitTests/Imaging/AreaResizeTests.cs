using Armaria.Server.Imaging;
using Xunit;

namespace Armaria.UnitTests.Imaging;

public sealed class AreaResizeTests
{
    [Fact]
    public void TwoByTwoToOne_AveragesAllFour()
    {
        byte[] gray = { 0, 100, 200, 60 };

        byte[] result = AreaResize.Resize(gray, 2, 2, 1, 1, 1);

        Assert.Equal(new byte[] { 90 }, result);
    }

    [Fact]
    public void ThreeToTwo_WeightsPartialPixels()
    {
        // Output pixel 0 covers source 0 fully and half of source 1: (0*1 + 90*0.5) / 1.5 = 30.
        byte[] row = { 0, 90, 180 };

        byte[] result = AreaResize.Resize(row, 3, 1, 2, 1, 1);

        Assert.Equal(new byte[] { 30, 150 }, result);
    }

    [Fact]
    public void SolidColour_StaysExact()
    {
        byte[] rgba = new byte[64 * 48 * 4];
        for (int i = 0; i < rgba.Length; i += 4)
        {
            rgba[i] = 10;
            rgba[i + 1] = 200;
            rgba[i + 2] = 77;
            rgba[i + 3] = 255;
        }

        byte[] result = AreaResize.Resize(rgba, 64, 48, 7, 5, 4);

        for (int i = 0; i < result.Length; i += 4)
        {
            Assert.Equal(new byte[] { 10, 200, 77, 255 }, result[i..(i + 4)]);
        }
    }

    [Fact]
    public void FineStripes_BlendToGrey_NotAliased()
    {
        // 1-pixel black/white columns shrunk 4x: every output pixel must be mid-grey. A
        // point-sampling filter would produce solid black or white (aliasing).
        byte[] stripes = new byte[400];
        for (int i = 0; i < stripes.Length; i++)
        {
            stripes[i] = (byte)(i % 2 == 0 ? 0 : 255);
        }

        byte[] result = AreaResize.Resize(stripes, 400, 1, 100, 1, 1);

        Assert.All(result, v => Assert.InRange(v, 127, 128));
    }
}
