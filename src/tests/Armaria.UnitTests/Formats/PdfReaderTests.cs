using System.IO;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Formats.Models;
using Armaria.Server.Formats.Pdf;
using Xunit;

namespace Armaria.UnitTests.Formats;

public sealed class PdfReaderTests
{
    public static TheoryData<string, byte[]> EveryLayout => new TheoryData<string, byte[]>
    {
        { "cross-reference table", TestPdfs.Pdf(33, "Field Notes", "Ada Lovelace") },
        { "object streams", TestPdfs.WithObjectStreams(33, "Field Notes", "Ada Lovelace") },
    };

    [Theory]
    [MemberData(nameof(EveryLayout))]
    public void InfoAndPages_ReadTheSameInEveryLayout(string layout, byte[] pdf)
    {
        BookFileInfo info = PdfReader.Read(new MemoryStream(pdf));

        Assert.True(info.PageCount == 33, layout);
        Assert.Equal(FileFormat.Pdf, info.Format);
        Assert.Equal(FileProtection.None, info.Protection);
        Assert.Equal("Field Notes", info.Title);
        ContributorInfo author = Assert.Single(info.Contributors);
        Assert.Equal(("Ada Lovelace", "aut"), (author.Name, author.Role));
        // One resource per page, weighted equally.
        Assert.Equal(33, info.Resources.Count);
        Assert.All(info.Resources, r => Assert.Equal(1, r.SizeBytes));
        // PDFs are never rendered for covers.
        Assert.Null(info.Cover);
    }

    [Fact]
    public void OwnerPasswordOnly_OpensAndReadsAsUnprotected()
    {
        BookFileInfo info = PdfReader.Read(new MemoryStream(TestPdfs.Encrypted(4, "Field Notes", userPassword: "", ownerPassword: "owner")));

        Assert.Equal(FileProtection.None, info.Protection);
        Assert.Equal(4, info.PageCount);
        Assert.Equal("Field Notes", info.Title);
    }

    [Fact]
    public void UserPassword_IsFlaggedNotRead()
    {
        BookFileInfo info = PdfReader.Read(new MemoryStream(TestPdfs.Encrypted(4, "Field Notes", userPassword: "secret", ownerPassword: "owner")));

        Assert.Equal(FileProtection.Password, info.Protection);
        Assert.Null(info.PageCount);
        Assert.Null(info.Title);
        Assert.Empty(info.Resources);
    }

    [Fact]
    public void NoInfoDictionary_NoTitleOrAuthor()
    {
        BookFileInfo info = PdfReader.Read(new MemoryStream(TestPdfs.Pdf(12)));

        Assert.Equal(12, info.PageCount);
        Assert.Null(info.Title);
        Assert.Empty(info.Contributors);
    }
}
