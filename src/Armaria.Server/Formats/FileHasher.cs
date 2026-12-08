using System;
using System.Buffers;
using System.IO;
using System.Security.Cryptography;

namespace Armaria.Server.Formats;

public static class FileHasher
{
    private const int SampleSize = 1024;

    // Both hashes; the stream must be seekable. Reads the whole file once for SHA-256.
    public static FileHashes Compute(Stream stream)
    {
        return new FileHashes { Sha256 = Sha256(stream), KoreaderMd5 = KoreaderPartialMd5(stream) };
    }

    public static string Sha256(Stream stream)
    {
        stream.Position = 0;
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }

    // KOReader's util.partialMD5: 1 KB samples at offsets 1024 << (2*i) for i = -1..10,
    // stopping at the end of the file. LuaJIT masks the shift count to 5 bits, so i = -1
    // shifts by 30 and the 32-bit result is 0: the first sample is at offset 0. Checked
    // against digests KOReader itself sent from a Kobo.
    public static string KoreaderPartialMd5(Stream stream)
    {
        using IncrementalHash md5 = IncrementalHash.CreateHash(HashAlgorithmName.MD5);
        byte[] buffer = ArrayPool<byte>.Shared.Rent(SampleSize);
        try
        {
            for (int i = -1; i <= 10; i++)
            {
                long offset = i < 0 ? 0 : (long)SampleSize << (2 * i);
                if (offset >= stream.Length)
                {
                    break;
                }
                stream.Position = offset;
                int read = stream.ReadAtLeast(buffer.AsSpan(0, SampleSize), SampleSize, throwOnEndOfStream: false);
                if (read == 0)
                {
                    break;
                }
                md5.AppendData(buffer, 0, read);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
        return Convert.ToHexStringLower(md5.GetHashAndReset());
    }
}
