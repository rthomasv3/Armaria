using System;
using System.IO;
using Armaria.Server.Storage;
using Xunit;

namespace Armaria.UnitTests.Storage;

public sealed class WriteProblemsTests
{
    // On Linux an IOException from the system carries its error number: 30 read-only file
    // system, 28 no space left, 122 quota exceeded.
    [Theory]
    [InlineData(30, WriteProblem.ReadOnly)]
    [InlineData(28, WriteProblem.Full)]
    [InlineData(122, WriteProblem.Full)]
    [InlineData(5, WriteProblem.Other)]
    public void IoErrors_ByTheSystemsNumber(int number, WriteProblem expected)
    {
        Assert.Equal(expected, WriteProblems.Of(new IOException("x", number)));
    }

    [Fact]
    public void OtherFailures()
    {
        Assert.Equal(WriteProblem.NotAllowed, WriteProblems.Of(new UnauthorizedAccessException("x")));
        Assert.Equal(WriteProblem.Missing, WriteProblems.Of(new DirectoryNotFoundException("x")));
        Assert.Equal(WriteProblem.Missing, WriteProblems.Of(new FileNotFoundException("x")));
        Assert.Equal(WriteProblem.Other, WriteProblems.Of(new IOException("x")));
    }

    [Fact]
    public void OnlyDiskFailuresCount()
    {
        Assert.True(WriteProblems.IsWriteFailure(new IOException("x")));
        Assert.True(WriteProblems.IsWriteFailure(new UnauthorizedAccessException("x")));
        Assert.False(WriteProblems.IsWriteFailure(new InvalidOperationException("x")));
    }
}
