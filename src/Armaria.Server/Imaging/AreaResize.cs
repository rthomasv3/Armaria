using System;

namespace Armaria.Server.Imaging;

// Area averaging: each output pixel is the coverage-weighted mean of the source pixels
// under it - the textbook anti-aliased downscale. Separable (horizontal, then vertical),
// with per-column weights precomputed once. Downscale only (or same size).
// Chosen over Skia's cubic filters, which alias badly on big shrinks (compared on real covers).
public static class AreaResize
{
    public static byte[] Resize(byte[] source, int sourceWidth, int sourceHeight, int width, int height, int channels)
    {
        (int[] xStart, float[][] xWeights) = Weights(sourceWidth, width);
        (int[] yStart, float[][] yWeights) = Weights(sourceHeight, height);

        float[] horizontal = new float[width * sourceHeight * channels];
        for (int y = 0; y < sourceHeight; y++)
        {
            int rowIn = y * sourceWidth * channels;
            int rowOut = y * width * channels;
            for (int x = 0; x < width; x++)
            {
                float[] weights = xWeights[x];
                int start = rowIn + xStart[x] * channels;
                for (int c = 0; c < channels; c++)
                {
                    float sum = 0;
                    for (int i = 0; i < weights.Length; i++)
                    {
                        sum += source[start + i * channels + c] * weights[i];
                    }
                    horizontal[rowOut + x * channels + c] = sum;
                }
            }
        }

        byte[] result = new byte[width * height * channels];
        int stride = width * channels;
        for (int y = 0; y < height; y++)
        {
            float[] weights = yWeights[y];
            int start = yStart[y] * stride;
            int rowOut = y * stride;
            for (int i = 0; i < stride; i++)
            {
                float sum = 0;
                for (int j = 0; j < weights.Length; j++)
                {
                    sum += horizontal[start + j * stride + i] * weights[j];
                }
                result[rowOut + i] = (byte)Math.Clamp(MathF.Round(sum), 0, 255);
            }
        }
        return result;
    }

    // For each output index: the first source index and normalized coverage weights.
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
            float[] w = new float[last - first + 1];
            for (int i = first; i <= last; i++)
            {
                w[i - first] = (float)((Math.Min(to, i + 1) - Math.Max(from, i)) / scale);
            }
            starts[o] = first;
            weights[o] = w;
        }
        return (starts, weights);
    }
}
