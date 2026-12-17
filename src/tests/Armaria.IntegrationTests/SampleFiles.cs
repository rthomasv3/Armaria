using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security;
using System.Text;
using Armaria.UnitTests.Formats;
using SkiaSharp;

namespace Armaria.IntegrationTests;

// Books and comics written to disk for tests that scan, import and serve real files. They're
// built with the unit tests' builders, but with real images, so covers and comic pages
// decode and resize. The titles are public-domain books; "Harbor Lights" is made up.
public static class SampleFiles
{
    public const int ComicPages = 40;
    public const int ComicPageWidth = 400;
    // The sample comic's two-page spreads (indexes), twice as wide as a page.
    public static readonly int[] DoublePages = { 8, 21 };

    private static readonly Lazy<byte[]> SampleComic = new Lazy<byte[]>(BuildSampleComic);

    // A plain picture: a colored background and a lighter rectangle.
    public static byte[] Jpeg(int width, int height, int seed = 0)
    {
        using SKBitmap bitmap = new SKBitmap(width, height);
        using (SKCanvas canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColor.FromHsl(seed * 37 % 360, 40, 45));
            using SKPaint paint = new SKPaint { Color = SKColor.FromHsl(seed * 37 % 360, 40, 80) };
            canvas.DrawRect(width / 4f, height / 4f, width / 2f, height / 2f, paint);
        }
        using SKData data = bitmap.Encode(SKEncodedImageFormat.Jpeg, 80);
        return data.ToArray();
    }

    public sealed class Book
    {
        public string Title { get; init; }
        public string Author { get; init; }
        // Written as the author's file-as; left out, the server works one out.
        public string AuthorSort { get; init; }
        public string Isbn { get; init; }
        public string Series { get; init; }
        public double? SeriesPosition { get; init; }
        public string[] Subjects { get; init; } = Array.Empty<string>();
        public string Description { get; init; }
        public int Chapters { get; init; } = 3;
        // The cover's width (1.5 times as tall), or 0 for none.
        public int CoverWidth { get; init; } = 600;
    }

    public static string Epub(string path, Book book)
    {
        string fileAs = book.AuthorSort != null ? $@" opf:file-as=""{Escape(book.AuthorSort)}""" : "";
        StringBuilder metadata = new StringBuilder();
        metadata.Append($"<dc:title>{Escape(book.Title)}</dc:title>");
        metadata.Append($@"<dc:creator opf:role=""aut""{fileAs}>{Escape(book.Author)}</dc:creator>");
        metadata.Append("<dc:language>en</dc:language>");
        if (book.Isbn != null)
        {
            metadata.Append($@"<dc:identifier opf:scheme=""ISBN"">{book.Isbn}</dc:identifier>");
        }
        if (book.Description != null)
        {
            metadata.Append($"<dc:description>{Escape(book.Description)}</dc:description>");
        }
        foreach (string subject in book.Subjects)
        {
            metadata.Append($"<dc:subject>{Escape(subject)}</dc:subject>");
        }
        if (book.Series != null)
        {
            metadata.Append($@"<meta name=""calibre:series"" content=""{Escape(book.Series)}""/>");
            metadata.Append($@"<meta name=""calibre:series_index"" content=""{book.SeriesPosition}""/>");
        }

        StringBuilder manifest = new StringBuilder();
        StringBuilder spine = new StringBuilder();
        Dictionary<string, string> chapters = new Dictionary<string, string>();
        for (int i = 1; i <= book.Chapters; i++)
        {
            manifest.Append($@"<item id=""ch{i}"" href=""ch{i}.xhtml"" media-type=""application/xhtml+xml""/>");
            spine.Append($@"<itemref idref=""ch{i}""/>");
            chapters[$"OEBPS/ch{i}.xhtml"] = $"<html xmlns=\"http://www.w3.org/1999/xhtml\"><body><h1>Chapter {i}</h1><p>Text.</p></body></html>";
        }
        Dictionary<string, byte[]> files = new Dictionary<string, byte[]>();
        if (book.CoverWidth > 0)
        {
            manifest.Append(@"<item id=""cover"" href=""cover.jpg"" media-type=""image/jpeg"" properties=""cover-image""/>");
            files["OEBPS/cover.jpg"] = Jpeg(book.CoverWidth, book.CoverWidth * 3 / 2, book.Title.Length);
        }

        string opf = $@"<?xml version=""1.0""?>
<package xmlns=""http://www.idpf.org/2007/opf"" version=""3.0"">
  <metadata xmlns:dc=""http://purl.org/dc/elements/1.1/"" xmlns:opf=""http://www.idpf.org/2007/opf"">{metadata}</metadata>
  <manifest>{manifest}</manifest>
  <spine>{spine}</spine>
</package>";
        using MemoryStream epub = TestBooks.Epub(chapters, opf, files);
        return Write(path, epub.ToArray());
    }

    // MOBI 6, or KF8 (AZW3), with the cover as its only image record.
    public static string Mobi(string path, Book book, bool kf8)
    {
        Dictionary<int, byte[]> exth = new Dictionary<int, byte[]> { [100] = TestBooks.Utf8(book.Author) };
        List<byte[]> images = new List<byte[]>();
        if (book.CoverWidth > 0)
        {
            exth[201] = new byte[4];
            images.Add(Jpeg(book.CoverWidth, book.CoverWidth * 3 / 2, book.Title.Length));
        }
        using MemoryStream mobi = TestBooks.Mobi(0, kf8 ? 8 : 6, book.Title, exth, images: images);
        return Write(path, mobi.ToArray());
    }

    public static string Pdf(string path, string title, string author, int pages = 12)
    {
        return Write(path, TestPdfs.Pdf(pages, title, author));
    }

    // Needs a password to open.
    public static string LockedPdf(string path, string title)
    {
        return Write(path, TestPdfs.Encrypted(4, title, userPassword: "secret", ownerPassword: "owner"));
    }

    // "Harbor Lights" volume 1: 40 pages named 001.jpg to 040.jpg, with a ComicInfo.xml that
    // tags it right to left and marks the two-page spreads.
    public static string Comic(string path)
    {
        return Write(path, SampleComic.Value);
    }

    // "Harbor Lights" volume 1 as a store sells manga: a fixed-layout, right-to-left EPUB,
    // one page for each picture. The cover comes first in the spine, so the pages' order
    // isn't their names' order.
    public static string ComicEpub(string path, int pages)
    {
        (string, byte[])[] images = Enumerable.Range(0, pages)
            .Select(n => (n == 0 ? "z-cover.jpg" : $"i-{n:000}.jpg", Jpeg(ComicPageWidth, 600, 200 + n)))
            .ToArray();
        using MemoryStream epub = TestComics.Epub(images);
        return Write(path, epub.ToArray());
    }

    // No ComicInfo.xml: only pages.
    public static string UntaggedComic(string path, int pages)
    {
        (string, byte[])[] entries = Enumerable.Range(1, pages)
            .Select(n => ($"page {n:00}.jpg", Jpeg(ComicPageWidth, 600, 100 + n)))
            .ToArray();
        using MemoryStream cbz = TestComics.Cbz(entries);
        return Write(path, cbz.ToArray());
    }

    private static byte[] BuildSampleComic()
    {
        string pages = string.Concat(DoublePages.Select(i => $@"<Page Image=""{i}"" DoublePage=""True"" />"));
        string comicInfo = TestComics.ComicInfo(@"
  <Title>The Lighthouse (sample)</Title>
  <Series>Harbor Lights</Series>
  <Volume>1</Volume>
  <Number>1</Number>
  <Year>2001</Year>
  <Writer>Mira Tanaka</Writer>
  <Penciller>Mira Tanaka</Penciller>
  <Publisher>Tidewater Press</Publisher>
  <Genre>Fantasy</Genre>
  <Tags>Dark Fantasy</Tags>
  <LanguageISO>en</LanguageISO>
  <Manga>YesAndRightToLeft</Manga>", pages);
        List<(string, byte[])> entries = new List<(string, byte[])> { TestComics.Text("ComicInfo.xml", comicInfo) };
        for (int i = 0; i < ComicPages; i++)
        {
            int width = DoublePages.Contains(i) ? ComicPageWidth * 2 : ComicPageWidth;
            entries.Add(($"{i + 1:000}.jpg", Jpeg(width, 600, i)));
        }
        using MemoryStream cbz = TestComics.Cbz(entries.ToArray());
        return cbz.ToArray();
    }

    private static string Write(string path, byte[] content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllBytes(path, content);
        return path;
    }

    private static string Escape(string text)
    {
        return SecurityElement.Escape(text);
    }
}
