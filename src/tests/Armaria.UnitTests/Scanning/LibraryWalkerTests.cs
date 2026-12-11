using System.Linq;
using Armaria.Server.Scanning;
using Armaria.Server.Scanning.Models;
using Armaria.UnitTests.Fakes;
using Xunit;

namespace Armaria.UnitTests.Scanning;

public sealed class LibraryWalkerTests
{
    private const string Root = "/library/Books";

    private readonly FakeFileSystem _files = new FakeFileSystem();

    [Fact]
    public void FindsBooksAndUnsupportedFiles_IgnoresTheRest()
    {
        _files.Directories.Add(Root);
        Add("Frank Herbert/Dune/Dune.epub", 120);
        Add("Frank Herbert/Dune/Dune.MOBI");
        Add("Frank Herbert/Dune/cover.jpg");
        Add("Frank Herbert/Dune/metadata.opf");
        Add("Berserk v01.cbz");
        Add("Old/Book.lit");
        Add("Notes.txt");

        WalkResult result = new LibraryWalker(_files).Walk(Root);

        Assert.Equal(WalkStatus.Complete, result.Status);
        Assert.Equal(new[] { "Berserk v01.cbz", "Frank Herbert/Dune/Dune.MOBI", "Frank Herbert/Dune/Dune.epub", "Old/Book.lit" },
            result.Files.Select(f => f.RelativePath));
        FoundFile epub = result.Files.Single(f => f.Name == "Dune.epub");
        Assert.Equal(FoundFileKind.Book, epub.Kind);
        Assert.Equal(120, epub.SizeBytes);
        Assert.Equal(1000, epub.ModifiedAt);
        FoundFile cbz = result.Files.Single(f => f.Name == "Berserk v01.cbz");
        Assert.Equal(FoundFileKind.Unsupported, cbz.Kind);
        Assert.Equal("Comic archives belong in a Comics library.", cbz.Problem);
        Assert.Null(epub.Problem);
    }

    [Fact]
    public void HiddenFilesAndFolders_AreSkippedWithEverythingInside()
    {
        Add("Dune/Dune.epub");
        Add(".caltrash/Old/Old.epub");
        Add("Dune/.hidden.epub");
        Add("Series/.recycle/Gone/Gone.epub");

        WalkResult result = new LibraryWalker(_files).Walk(Root);

        Assert.Equal("Dune/Dune.epub", Assert.Single(result.Files).RelativePath);
    }

    [Fact]
    public void MissingRoot_IsRootMissing()
    {
        Assert.Equal(WalkStatus.RootMissing, new LibraryWalker(_files).Walk(Root).Status);
    }

    [Fact]
    public void EmptyRoot_IsRootEmpty()
    {
        _files.Directories.Add(Root);

        Assert.Equal(WalkStatus.RootEmpty, new LibraryWalker(_files).Walk(Root).Status);
    }

    // Armaria's own uploads folder is never part of the library: a share that isn't mounted
    // still looks empty after an upload was tried on it.
    [Fact]
    public void RootWithOnlyTheUploadsFolder_IsRootEmpty()
    {
        Add(".armaria-uploads/0123.part");

        Assert.Equal(WalkStatus.RootEmpty, new LibraryWalker(_files).Walk(Root).Status);

        _files.Files.Clear();
        _files.Directories.Add(Root);
        _files.Directories.Add(Root + "/.armaria-uploads");
        Assert.Equal(WalkStatus.RootEmpty, new LibraryWalker(_files).Walk(Root).Status);

        _files.Directories.Add(Root + "/.other");
        Assert.Equal(WalkStatus.Complete, new LibraryWalker(_files).Walk(Root).Status);
    }

    [Fact]
    public void EmptyRoot_Allowed_IsCompleteWithNothingFound()
    {
        _files.Directories.Add(Root);

        WalkResult result = new LibraryWalker(_files).Walk(Root, allowEmpty: true);

        Assert.Equal(WalkStatus.Complete, result.Status);
        Assert.Empty(result.Files);
        // A root that isn't there stays skipped.
        _files.Directories.Clear();
        Assert.Equal(WalkStatus.RootMissing, new LibraryWalker(_files).Walk(Root, allowEmpty: true).Status);
    }

    [Fact]
    public void RootWithOnlyIgnoredFiles_IsCompleteWithNothingFound()
    {
        Add("readme.txt");

        WalkResult result = new LibraryWalker(_files).Walk(Root);

        Assert.Equal(WalkStatus.Complete, result.Status);
        Assert.Empty(result.Files);
    }

    [Fact]
    public void AFolderThatCantBeListed_FailsTheWholeWalk()
    {
        Add("A/A.epub");
        Add("B/B.epub");
        _files.FailList = true;
        _files.FailListFolder = Root + "/B";

        WalkResult result = new LibraryWalker(_files).Walk(Root);

        Assert.Equal(WalkStatus.Failed, result.Status);
        Assert.Equal("listing failed", result.Error);
        Assert.Empty(result.Files);
    }

    private void Add(string relativePath, int size = 1)
    {
        _files.WriteAllBytes(Root + "/" + relativePath, new byte[size]);
    }
}
