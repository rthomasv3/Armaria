using System;
using System.IO;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Formats.Models;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Exceptions;

namespace Armaria.Server.Formats.Pdf;

// PDFs through PdfPig: page count, Info
// Title/Author, and whether a password is needed. PDFs are never rendered for covers,
// and their creation date isn't a publication date, so neither is read.
public static class PdfReader
{
    public static BookFileInfo Read(Stream stream)
    {
        BookFileInfo info = new BookFileInfo { Format = FileFormat.Pdf };
        try
        {
            stream.Position = 0;
            using PdfDocument document = PdfDocument.Open(stream, new ParsingOptions { UseLenientParsing = true });
            // Owner-password-only PDFs open fine (IsEncrypted is true, but nothing is
            // locked for reading), so they count as unprotected.
            info.PageCount = document.NumberOfPages;
            info.Title = MetadataText.Clean(document.Information.Title);
            string author = MetadataText.Clean(document.Information.Author);
            if (author != null)
            {
                info.Contributors.Add(new ContributorInfo { Name = author, Role = "aut" });
            }

            // One resource per page, weighted equally for TotalProgression.
            for (int page = 0; page < document.NumberOfPages; page++)
            {
                info.Resources.Add(new ResourceInfo { Index = page, SizeBytes = 1 });
            }
        }
        catch (PdfDocumentEncryptedException)
        {
            // Needs a user password to open at all: unreadable here and in the reader.
            info.Protection = FileProtection.Password;
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // PdfPig throws several exception types on broken files (its own format
            // exceptions, but also index and argument errors from deep in the parser).
            throw new BookFormatException("PdfPig couldn't parse the PDF.", e);
        }
        return info;
    }
}
