using System;
using System.IO;
using System.Security.Cryptography;
using Armaria.Server.Formats;
using Xunit;

namespace Armaria.UnitTests.Formats;

public sealed class FileHasherTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(500)]
    [InlineData(2000)]
    public void PartialMd5_SmallFiles_HashEverything(int size)
    {
        // Samples at 0 and 1024 cover a whole file under 4096 bytes.
        byte[] data = Bytes(size);

        Assert.Equal(Convert.ToHexStringLower(MD5.HashData(data)), FileHasher.KoreaderPartialMd5(new MemoryStream(data)));
    }

    [Fact]
    public void PartialMd5_LargerFile_SamplesKoreadersOffsets()
    {
        byte[] data = Bytes(17000);
        // Offsets 0, 1024, 4096, 16384 (the next, 65536, is past the end); the last
        // sample is short: only 616 bytes remain after 16384.
        byte[] expected = [.. data.AsSpan(0, 1024), .. data.AsSpan(1024, 1024), .. data.AsSpan(4096, 1024), .. data.AsSpan(16384, 616)];

        Assert.Equal(Convert.ToHexStringLower(MD5.HashData(expected)), FileHasher.KoreaderPartialMd5(new MemoryStream(data)));
    }

    [Fact]
    public void Sha256_IsWholeFile()
    {
        byte[] data = Bytes(5000);

        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(data)), FileHasher.Sha256(new MemoryStream(data)));
    }

    private static byte[] Bytes(int size)
    {
        byte[] data = new byte[size];
        new Random(42).NextBytes(data);
        return data;
    }
}
