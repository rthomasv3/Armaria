using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Armaria.Server.Scanning;
using Armaria.Server.Scanning.Models;
using Armaria.Server.Storage;
using Xunit;

namespace Armaria.IntegrationTests.Scanning;

// The walker and grouper on a real folder tree (the walk never opens files, so the
// files are a few placeholder bytes).
public sealed class LibraryWalkerDiskTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"armaria-walk-{Guid.NewGuid():N}");

    public LibraryWalkerDiskTests()
    {
        Directory.CreateDirectory(_root);
    }

    [Fact]
    public void ConventionLayout_GroupsIntoBooksAndEditions()
    {
        Add("J. R. R. Tolkien/The Return of the King/The Return of the King.epub");
        Add("J. R. R. Tolkien/The Return of the King/The Return of the King.azw3");
        Add("J. R. R. Tolkien/The Return of the King/The Return of the King - Illustrated.epub");
        Add("J. R. R. Tolkien/The Return of the King/cover.jpg");
        Add("Brandon Sanderson/Tress of the Emerald Sea/Tress of the Emerald Sea.epub");
        Add("Misc/Swords Against Wizardry.mobi");
        Add("Misc/Berserk v01.cbz");
        Add(".caltrash/Deleted/Deleted.epub");
        Add("Loose.pdf");

        WalkResult walk = new LibraryWalker(new FileSystem()).Walk(_root);
        List<FoundBook> books = BookGrouper.Group(walk.Files);

        Assert.Equal(WalkStatus.Complete, walk.Status);
        Assert.Equal(new[] { "Berserk v01.cbz" }, walk.Files.Where(f => f.Kind == FoundFileKind.Unsupported).Select(f => f.Name));
        Assert.Equal(new[]
        {
            "Brandon Sanderson/Tress of the Emerald Sea",
            "J. R. R. Tolkien/The Return of the King",
            "Loose.pdf",
            "Misc/Swords Against Wizardry.mobi",
        }, books.Select(b => b.Key));
        FoundBook king = books[1];
        Assert.Equal(new[] { "Standard", "Illustrated" }, king.Editions.Select(e => e.Name));
        Assert.Equal(new[] { "The Return of the King.epub", "The Return of the King.azw3" }, king.Editions[0].Files.Select(f => f.Name));
        Assert.True(king.Editions[0].Files[0].ModifiedAt > 0);
    }

    [Fact]
    public void SymlinkedFolders_AreNotFollowed()
    {
        Add("Dune/Dune.epub");
        Directory.CreateSymbolicLink(Path.Combine(_root, "Dune", "loop"), _root);

        WalkResult walk = new LibraryWalker(new FileSystem()).Walk(_root);

        Assert.Equal(WalkStatus.Complete, walk.Status);
        Assert.Equal("Dune/Dune.epub", Assert.Single(walk.Files).RelativePath);
    }

    [Fact]
    public void EmptyAndMissingRoots_AreSkipped()
    {
        Assert.Equal(WalkStatus.RootEmpty, new LibraryWalker(new FileSystem()).Walk(_root).Status);
        Assert.Equal(WalkStatus.RootMissing, new LibraryWalker(new FileSystem()).Walk(_root + "-gone").Status);
    }

    public void Dispose()
    {
        Directory.Delete(_root, recursive: true);
    }

    private void Add(string relativePath)
    {
        string path = Path.Combine(_root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllBytes(path, new byte[] { 1, 2, 3 });
    }
}
