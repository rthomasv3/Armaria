using System;
using System.IO;
using Armaria.Server.Storage;
using Xunit;

namespace Armaria.IntegrationTests;

// The real file system's move, on a real folder: how an upload leaves staging.
public sealed class FileSystemDiskTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"armaria-fs-{Guid.NewGuid():N}");
    private readonly FileSystem _files = new FileSystem();

    public FileSystemDiskTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, ".armaria-uploads"));
    }

    public void Dispose()
    {
        Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void MoveFile_MakesTheFolders_AndKeepsTheFileAsItWas()
    {
        string staged = Path.Combine(_root, ".armaria-uploads", "abc.part");
        File.WriteAllBytes(staged, new byte[] { 1, 2, 3 });
        DateTime modified = new DateTime(2024, 5, 6, 7, 8, 9, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(staged, modified);
        string destination = Path.Combine(_root, "Frank Herbert", "Dune", "Dune.epub");

        _files.MoveFile(staged, destination);

        Assert.False(File.Exists(staged));
        Assert.Equal(new byte[] { 1, 2, 3 }, File.ReadAllBytes(destination));
        Assert.Equal(modified, File.GetLastWriteTimeUtc(destination));
        Assert.Equal(new DateTimeOffset(modified).ToUnixTimeMilliseconds(), _files.GetFile(destination).ModifiedAt);
    }

    [Fact]
    public void MoveFile_NeverReplacesAFile()
    {
        string staged = Path.Combine(_root, ".armaria-uploads", "abc.part");
        File.WriteAllBytes(staged, new byte[] { 1, 2, 3 });
        string destination = Path.Combine(_root, "Dune", "Dune.epub");
        Directory.CreateDirectory(Path.GetDirectoryName(destination));
        File.WriteAllBytes(destination, new byte[] { 9 });

        Exception refused = Assert.ThrowsAny<IOException>(() => _files.MoveFile(staged, destination));

        Assert.True(WriteProblems.IsWriteFailure(refused));
        Assert.Equal(new byte[] { 9 }, File.ReadAllBytes(destination));
        Assert.Equal(new byte[] { 1, 2, 3 }, File.ReadAllBytes(staged));
    }

    [Fact]
    public void MoveFile_AFileThatIsntThere_Throws()
    {
        Assert.ThrowsAny<IOException>(() => _files.MoveFile(Path.Combine(_root, "nope.part"), Path.Combine(_root, "Dune", "Dune.epub")));
    }
}
