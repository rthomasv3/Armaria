using System;
using Armaria.Server.Imaging;
using Xunit;

namespace Armaria.UnitTests.Imaging;

public sealed class AreaResizeTests
{
    [Fact]
    public void TwoByTwoToOne_AveragesAllFour()
    {
        byte[] gray = { 0, 100, 200, 60 };

        byte[] result = Resize(gray, 2, 2, 1, 1, 1);

        Assert.Equal(new byte[] { 90 }, result);
    }

    [Fact]
    public void ThreeToTwo_WeightsPartialPixels()
    {
        // Output pixel 0 covers source 0 fully and half of source 1: (0*1 + 90*0.5) / 1.5 = 30.
        byte[] row = { 0, 90, 180 };

        byte[] result = Resize(row, 3, 1, 2, 1, 1);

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

        byte[] result = Resize(rgba, 64, 48, 7, 5, 4);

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

        byte[] result = Resize(stripes, 400, 1, 100, 1, 1);

        Assert.All(result, v => Assert.InRange(v, 127, 128));
    }

    // The resize works a few rows at a time; its pixels must be exactly those of the plain
    // two-pass form (every row shrunk sideways into a whole intermediate image, then every
    // column shrunk down it), at whole and uneven ratios, in color and in grey.
    [Theory]
    [InlineData(181, 256, 128, 181, 4)]
    [InlineData(181, 256, 32, 45, 4)]
    [InlineData(200, 120, 100, 60, 4)]
    [InlineData(97, 143, 96, 142, 4)]
    [InlineData(64, 64, 64, 64, 4)]
    [InlineData(300, 7, 11, 1, 4)]
    [InlineData(181, 256, 128, 181, 1)]
    [InlineData(250, 250, 3, 3, 1)]
    [InlineData(5, 400, 2, 150, 3)]
    public void MatchesThePlainTwoPassForm(int sourceWidth, int sourceHeight, int width, int height, int channels)
    {
        byte[] source = new byte[sourceWidth * sourceHeight * channels];
        new Random(sourceWidth * 31 + height).NextBytes(source);

        byte[] result = Resize(source, sourceWidth, sourceHeight, width, height, channels);

        Assert.Equal(TwoPass(source, sourceWidth, sourceHeight, width, height, channels), result);
    }

    private static byte[] Resize(byte[] source, int sourceWidth, int sourceHeight, int width, int height, int channels)
    {
        byte[] result = new byte[width * height * channels];
        AreaResize.Resize(source, sourceWidth, sourceHeight, result, width, height, channels);
        return result;
    }

    private static byte[] TwoPass(byte[] source, int sourceWidth, int sourceHeight, int width, int height, int channels)
    {
        (int[] xStart, float[][] xWeights) = Weights(sourceWidth, width);
        (int[] yStart, float[][] yWeights) = Weights(sourceHeight, height);
        float[] horizontal = new float[width * sourceHeight * channels];
        for (int y = 0; y < sourceHeight; y++)
        {
            for (int x = 0; x < width; x++)
            {
                for (int c = 0; c < channels; c++)
                {
                    float sum = 0;
                    for (int i = 0; i < xWeights[x].Length; i++)
                    {
                        sum += source[(y * sourceWidth + xStart[x] + i) * channels + c] * xWeights[x][i];
                    }
                    horizontal[(y * width + x) * channels + c] = sum;
                }
            }
        }

        byte[] result = new byte[width * height * channels];
        int stride = width * channels;
        for (int y = 0; y < height; y++)
        {
            for (int i = 0; i < stride; i++)
            {
                float sum = 0;
                for (int j = 0; j < yWeights[y].Length; j++)
                {
                    sum += horizontal[(yStart[y] + j) * stride + i] * yWeights[y][j];
                }
                result[y * stride + i] = (byte)Math.Clamp(MathF.Round(sum), 0, 255);
            }
        }
        return result;
    }

    // For each output index: the first source index it covers and how much of each.
    private static (int[] Start, float[][] Weights) Weights(int sourceSize, int size)
    {
        int[] starts = new int[size];
        float[][] weights = new float[size][];
        double scale = (double)sourceSize / size;
        for (int o = 0; o < size; o++)
        {
            double from = o * scale;
            double to = Math.Min(sourceSize, from + scale);
            int first = (int)from;
            int last = Math.Min(sourceSize - 1, (int)Math.Ceiling(to) - 1);
            weights[o] = new float[last - first + 1];
            for (int i = first; i <= last; i++)
            {
                weights[o][i - first] = (float)((Math.Min(to, i + 1) - Math.Max(from, i)) / scale);
            }
            starts[o] = first;
        }
        return (starts, weights);
    }
}
