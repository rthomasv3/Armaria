using System;
using System.Numerics;

namespace Armaria.Server.Imaging;

// Area averaging: each output pixel is the coverage-weighted mean of the source pixels
// under it - the textbook anti-aliased downscale. Separable (horizontal, then vertical),
// with per-column weights precomputed once. Downscale only (or same size).
// Chosen over Skia's cubic filters, which alias badly on big shrinks (compared on real covers).
// Works a few rows at a time: an output row needs only the source rows under it, so those
// are shrunk sideways as they're reached and kept just until the rows below no longer use
// them. Nothing the size of the image is allocated (a comic page shrunk through a whole
// intermediate image took tens of megabytes a request).
public static class AreaResize
{
    // `source` and `target` are rows of `channels` bytes a pixel with no padding; `target`
    // holds width × height pixels.
    public static void Resize(ReadOnlySpan<byte> source, int sourceWidth, int sourceHeight, Span<byte> target, int width, int height,
        int channels)
    {
        (int[] xStart, float[][] xWeights) = Weights(sourceWidth, width);
        (int[] yStart, float[][] yWeights) = Weights(sourceHeight, height);
        int sourceStride = sourceWidth * channels;
        int stride = width * channels;

        // The source rows under one output row, already shrunk sideways. Neighbouring output
        // rows share at most the row on their border, so each slot remembers which it holds.
        int kept = 0;
        foreach (float[] weights in yWeights)
        {
            kept = Math.Max(kept, weights.Length);
        }
        float[][] rows = new float[kept][];
        int[] holds = new int[kept];
        for (int i = 0; i < kept; i++)
        {
            rows[i] = new float[stride];
            holds[i] = -1;
        }

        float[] sums = new float[stride];
        for (int y = 0; y < height; y++)
        {
            float[] weights = yWeights[y];
            Array.Clear(sums);
            for (int j = 0; j < weights.Length; j++)
            {
                int row = yStart[y] + j;
                int slot = row % kept;
                if (holds[slot] != row)
                {
                    ShrinkRow(source.Slice(row * sourceStride, sourceStride), rows[slot], xStart, xWeights, channels);
                    holds[slot] = row;
                }
                AddWeighted(rows[slot], sums, weights[j]);
            }

            Span<byte> output = target.Slice(y * stride, stride);
            for (int i = 0; i < stride; i++)
            {
                output[i] = (byte)Math.Clamp(MathF.Round(sums[i]), 0, 255);
            }
        }
    }

    // One source row to the output's width, as unrounded sums.
    private static void ShrinkRow(ReadOnlySpan<byte> row, float[] output, int[] xStart, float[][] xWeights, int channels)
    {
        for (int x = 0; x < xWeights.Length; x++)
        {
            float[] weights = xWeights[x];
            int start = xStart[x] * channels;
            if (channels == 4)
            {
                // All four channels of a pixel at once; each still adds up in the same order.
                Vector4 sum = Vector4.Zero;
                for (int i = 0; i < weights.Length; i++)
                {
                    int at = start + i * 4;
                    sum += new Vector4(row[at], row[at + 1], row[at + 2], row[at + 3]) * weights[i];
                }
                sum.CopyTo(output.AsSpan(x * 4, 4));
            }
            else
            {
                for (int c = 0; c < channels; c++)
                {
                    float sum = 0;
                    for (int i = 0; i < weights.Length; i++)
                    {
                        sum += row[start + i * channels + c] * weights[i];
                    }
                    output[x * channels + c] = sum;
                }
            }
        }
    }

    // sums += row × weight, several values at a time where the processor can.
    private static void AddWeighted(float[] row, float[] sums, float weight)
    {
        int i = 0;
        if (Vector.IsHardwareAccelerated)
        {
            Vector<float> factor = new Vector<float>(weight);
            for (; i <= row.Length - Vector<float>.Count; i += Vector<float>.Count)
            {
                (new Vector<float>(sums, i) + new Vector<float>(row, i) * factor).CopyTo(sums, i);
            }
        }
        for (; i < row.Length; i++)
        {
            sums[i] += row[i] * weight;
        }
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
