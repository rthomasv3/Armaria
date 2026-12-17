using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;
using Armaria.Server.Formats.Cbz;
using Armaria.Server.Formats.Models;

namespace Armaria.Server.Formats.Epub;

// The pages of a comic EPUB (fixed-layout manga and comics, as stores sell them): every spine
// item is one page showing exactly one image and nothing else, the image a JPEG, PNG, WebP or
// GIF inside the file. The image is usually wrapped in a small XHTML page (<img>, or an SVG
// <image>); a spine item can also be the image itself. Page N is spine item N, which is also
// how e-readers that open the file as an EPUB count their place in it, so a place means the
// same page everywhere. An EPUB with any other kind of page isn't a comic: it's refused
// whole, never shown with pages missing.
internal static class EpubComicPages
{
    private const string BooksLibrary = "EPUB books belong in a Books library.";

    // Fills the resource index with the pages (the image's entry in the zip and its pixel
    // size) and sets the page count. Returns why the EPUB isn't a comic, or null when it is.
    // Throws BookFormatException for a page that's missing or can't be read.
    public static string Read(ZipArchive zip, List<(string Path, bool Image)> spine, BookFileInfo info)
    {
        string problem = spine.Count == 0 ? $"Not a comic EPUB: it has no pages. {BooksLibrary}" : null;
        List<ResourceInfo> pages = new List<ResourceInfo>();
        try
        {
            for (int i = 0; i < spine.Count && problem == null; i++)
            {
                string path = spine[i].Path;
                string imagePath = spine[i].Image ? path : ImageOfPage(zip, path, out problem);
                if (problem == null)
                {
                    ZipArchiveEntry entry = EpubReader.FindEntry(zip, imagePath)
                        ?? throw new BookFormatException($"The page '{path}' shows a picture that isn't in the file ('{imagePath}').");
                    (int Width, int Height)? size = CbzReader.ReadPageSize(entry, imagePath, out PageKind kind);
                    if (size != null)
                    {
                        pages.Add(new ResourceInfo
                        {
                            Index = i,
                            // Progress is by page count, as for a CBZ.
                            SizeBytes = 1,
                            EntryName = entry.FullName.Replace('\\', '/'),
                            Width = size.Value.Width,
                            Height = size.Value.Height,
                        });
                    }
                    else
                    {
                        problem = kind == PageKind.NotImage
                            ? $"Not a comic EPUB: the page '{path}' doesn't show a JPEG, PNG, WebP or GIF picture. {BooksLibrary}"
                            : $"Pages in {PageImage.Name(kind)} aren't supported ({imagePath}).";
                    }
                }
            }
        }
        catch (Exception e) when (e is InvalidDataException || e is EndOfStreamException)
        {
            throw new BookFormatException("A page in the EPUB can't be read.", e);
        }

        if (problem == null)
        {
            info.Resources.AddRange(pages);
            info.PageCount = pages.Count;
        }
        return problem;
    }

    // The one image an XHTML (or SVG) page shows, as its path inside the zip; `problem` says
    // why the page isn't a comic page when it has none, several, or text beside it.
    private static string ImageOfPage(ZipArchive zip, string path, out string problem)
    {
        XDocument page = EpubReader.LoadXml(zip, path) ?? throw new BookFormatException($"Missing page '{path}'.");
        XElement body = page.Root.Descendants().FirstOrDefault(e => e.Name.LocalName == "body") ?? page.Root;
        List<string> images = new List<string>();
        foreach (XElement element in body.DescendantsAndSelf())
        {
            // <img src>, or SVG <image xlink:href> / <image href>.
            string source = element.Name.LocalName == "img" ? (string)element.Attribute("src")
                : element.Name.LocalName == "image"
                    ? (string)element.Attribute(XName.Get("href", "http://www.w3.org/1999/xlink")) ?? (string)element.Attribute("href")
                    : null;
            if (source != null)
            {
                images.Add(source);
            }
        }
        bool text = body.DescendantNodes().OfType<XText>().Any(t => !string.IsNullOrWhiteSpace(t.Value) && !IsDescription(t.Parent));

        string what = null;
        if (images.Count == 0)
        {
            what = "has no picture";
        }
        else if (images.Count > 1)
        {
            what = "has more than one picture";
        }
        else if (text)
        {
            what = "has text beside its picture";
        }
        else if (images[0].StartsWith("data:", StringComparison.OrdinalIgnoreCase) || images[0].Contains("://"))
        {
            what = "shows a picture that isn't a file in the EPUB";
        }
        problem = what == null ? null : $"Not a comic EPUB: the page '{path}' {what}. {BooksLibrary}";

        string folder = path.Contains('/') ? path.Substring(0, path.LastIndexOf('/') + 1) : "";
        return problem == null ? EpubReader.ResolvePath(folder, EpubReader.StripFragment(images[0])) : null;
    }

    // Text that describes the page instead of being on it: SVG's <title> and <desc>, and
    // styles and scripts.
    private static bool IsDescription(XElement element)
    {
        bool description = false;
        for (XElement e = element; e != null && !description; e = e.Parent)
        {
            description = e.Name.LocalName is "title" or "desc" or "style" or "script" or "metadata";
        }
        return description;
    }
}
