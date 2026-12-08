using Microsoft.AspNetCore.Http;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Endpoints.Opds;
using Xunit;

namespace Armaria.UnitTests.Endpoints.Opds;

public sealed class OpdsEndpointsTests
{
    [Theory]
    // A ComicInfo title gets the number the app shows as a badge.
    [InlineData("The Golden Age", 3.0, "volume", null, "Vol. 3 · The Golden Age")]
    [InlineData("Night Shift", 12.0, "issue", null, "#12 · Night Shift")]
    [InlineData("Return", 1.0, "volume", 40.5, "Vol. 1, Ch. 40.5 · Return")]
    // A title from the file name already says it; a special has no number.
    [InlineData("Berserk v03", 3.0, "volume", null, "Berserk v03")]
    [InlineData("berserk c001", null, null, 1.0, "berserk c001")]
    [InlineData("Art Book", null, null, null, "Art Book")]
    public void ComicTitles(string title, double? volume, string kind, double? chapter, string expected)
    {
        ComicBookData book = new ComicBookData
        {
            Book = new BookSummaryData { Title = title },
            VolumeNumber = volume,
            VolumeKind = kind == "issue" ? VolumeKind.Issue : kind == "volume" ? VolumeKind.Volume : null,
            ChapterNumber = chapter,
        };

        Assert.Equal(expected, OpdsEndpoints.ComicTitle(book, "Berserk"));
    }

    [Theory]
    [InlineData("KOReader/2026.07.1 (Kobo_storm; Linux; arm; https://github.com/koreader/koreader) LuaSocket/3.1.0", true)]
    [InlineData("Moon+ Reader", false)]
    [InlineData("", false)]
    public void KOReader_IsKnownByItsUserAgent_AndGetsNoAzw3(string userAgent, bool koreader)
    {
        DefaultHttpContext context = new DefaultHttpContext();
        context.Request.Headers.UserAgent = userAgent;
        BookEntryData entry = new BookEntryData();
        entry.Files.Add(new EntryFileData { FileId = 1, Format = FileFormat.Epub });
        entry.Files.Add(new EntryFileData { FileId = 2, Format = FileFormat.Azw3 });

        Assert.Equal(koreader, OpdsEndpoints.IsKoReader(context));
        Assert.Equal(koreader ? 1 : 2, OpdsEndpoints.FilesFor(entry, koreader).Count);
    }
}
