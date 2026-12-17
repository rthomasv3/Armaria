using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Formats.Models;

namespace Armaria.Server.Formats.Epub;

// EPUB 2 and 3: OPF metadata (incl. Calibre's series tags), the DRM check, the spine as
// the resource index, and the cover. In a Comics library (ReadComic) the resource index is
// the page images instead.
public static class EpubReader
{
    private const string OpfNamespace = "http://www.idpf.org/2007/opf";
    private const string DcNamespace = "http://purl.org/dc/elements/1.1/";
    private const string ContainerNamespace = "urn:oasis:names:tc:opendocument:xmlns:container";
    private const string EncryptionNamespace = "http://www.w3.org/2001/04/xmlenc#";
    private const long MaxCoverBytes = 20 * 1024 * 1024;

    // Font obfuscation, not DRM: common in DRM-free books with embedded fonts.
    private static readonly HashSet<string> FontObfuscation = new HashSet<string>(StringComparer.Ordinal)
    {
        "http://www.idpf.org/2008/embedding",
        "http://ns.adobe.com/pdf/enc#RC",
    };

    public static BookFileInfo Read(Stream stream)
    {
        return Read(stream, false, out _);
    }

    // An EPUB in a Comics library: the same metadata and cover, with the resource index its
    // pages (one image for each spine item, as EpubComicPages reads them) and the reading
    // direction the spine gives. Unsupported, with the reason, when it isn't a comic. Its
    // series isn't read: a comic's series comes from its folder.
    public static ReadResult ReadComic(Stream stream)
    {
        BookFileInfo info = Read(stream, true, out string problem);
        return problem == null
            ? new ReadResult { Status = ReadStatus.Read, Info = info }
            : new ReadResult { Status = ReadStatus.Unsupported, Info = info, Problem = problem };
    }

    private static BookFileInfo Read(Stream stream, bool comic, out string problem)
    {
        BookFileInfo info = new BookFileInfo { Format = FileFormat.Epub };
        problem = null;
        ZipArchive zip;
        stream.Position = 0;
        try
        {
            zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        }
        catch (InvalidDataException e)
        {
            throw new BookFormatException("Not a readable zip archive.", e);
        }

        using (zip)
        {
            info.Protection = DetectDrm(zip);

            string opfPath = FindOpfPath(zip);
            XDocument opf = LoadXml(zip, opfPath) ?? throw new BookFormatException($"Missing package document '{opfPath}'.");
            XElement package = opf.Root;
            XElement metadata = package.Element(XName.Get("metadata", OpfNamespace));
            XElement manifest = package.Element(XName.Get("manifest", OpfNamespace));
            XElement spine = package.Element(XName.Get("spine", OpfNamespace));
            string opfFolder = opfPath.Contains('/') ? opfPath.Substring(0, opfPath.LastIndexOf('/') + 1) : "";

            Dictionary<string, XElement> manifestById = new Dictionary<string, XElement>(StringComparer.Ordinal);
            foreach (XElement item in manifest?.Elements(XName.Get("item", OpfNamespace)) ?? Enumerable.Empty<XElement>())
            {
                string id = (string)item.Attribute("id");
                if (id != null)
                {
                    manifestById.TryAdd(id, item);
                }
            }

            if (metadata != null)
            {
                ReadMetadata(metadata, info);
            }
            if (!comic)
            {
                ReadSpine(zip, spine, manifestById, opfFolder, info);
            }
            else
            {
                info.Series.Clear();
                // A protected file's pages can't be read; it's reported as protected instead.
                if (info.Protection == FileProtection.None)
                {
                    problem = EpubComicPages.Read(zip, SpineItems(spine, manifestById, opfFolder), info);
                }
                if ((string)spine?.Attribute("page-progression-direction") == "rtl")
                {
                    info.ReadingDirection = ReadingDirection.RightToLeft;
                }
            }
            if (info.Protection == FileProtection.None)
            {
                info.Cover = FindCover(zip, package, metadata, manifestById, opfFolder);
            }
        }
        return info;
    }

    private static FileProtection DetectDrm(ZipArchive zip)
    {
        FileProtection protection = FileProtection.None;
        // Adobe ADEPT and Apple FairPlay put their own files in META-INF.
        if (zip.GetEntry("META-INF/rights.xml") != null || zip.GetEntry("META-INF/sinf.xml") != null)
        {
            protection = FileProtection.Drm;
        }
        else
        {
            XDocument encryption = LoadXml(zip, "META-INF/encryption.xml");
            if (encryption != null)
            {
                foreach (XElement method in encryption.Descendants(XName.Get("EncryptionMethod", EncryptionNamespace)))
                {
                    if (!FontObfuscation.Contains((string)method.Attribute("Algorithm") ?? ""))
                    {
                        protection = FileProtection.Drm;
                        break;
                    }
                }
            }
        }
        return protection;
    }

    private static string FindOpfPath(ZipArchive zip)
    {
        XDocument container = LoadXml(zip, "META-INF/container.xml")
            ?? throw new BookFormatException("Missing META-INF/container.xml.");
        string path = null;
        foreach (XElement rootfile in container.Descendants(XName.Get("rootfile", ContainerNamespace)))
        {
            string mediaType = (string)rootfile.Attribute("media-type");
            if (mediaType == null || mediaType == "application/oebps-package+xml")
            {
                path = (string)rootfile.Attribute("full-path");
                if (path != null)
                {
                    break;
                }
            }
        }
        return path ?? throw new BookFormatException("container.xml names no package document.");
    }

    private static void ReadMetadata(XElement metadata, BookFileInfo info)
    {
        // EPUB 3 refinements: <meta refines="#id" property="...">value</meta>.
        Dictionary<string, List<XElement>> refinements = new Dictionary<string, List<XElement>>(StringComparer.Ordinal);
        // Calibre's EPUB 2 tags: <meta name="calibre:series" content="..."/>.
        Dictionary<string, string> namedMeta = new Dictionary<string, string>(StringComparer.Ordinal);
        List<XElement> collections = new List<XElement>();
        foreach (XElement meta in metadata.Elements(XName.Get("meta", OpfNamespace)))
        {
            string refines = (string)meta.Attribute("refines");
            string property = (string)meta.Attribute("property");
            string name = (string)meta.Attribute("name");
            if (refines != null && refines.StartsWith('#'))
            {
                string id = refines.Substring(1);
                if (!refinements.TryGetValue(id, out List<XElement> list))
                {
                    list = new List<XElement>();
                    refinements[id] = list;
                }
                list.Add(meta);
            }
            else if (property == "belongs-to-collection")
            {
                collections.Add(meta);
            }
            else if (name != null)
            {
                namedMeta.TryAdd(name, (string)meta.Attribute("content"));
            }
            else if (property != null && property.StartsWith("calibre:", StringComparison.Ordinal))
            {
                namedMeta.TryAdd(property, meta.Value);
            }
        }

        // Titles: EPUB 3 may mark main/subtitle; otherwise the first title is the title.
        List<XElement> titles = metadata.Elements(XName.Get("title", DcNamespace)).ToList();
        XElement mainTitle = titles.FirstOrDefault(t => Refinement(refinements, t, "title-type") == "main") ?? titles.FirstOrDefault();
        XElement subtitle = titles.FirstOrDefault(t => Refinement(refinements, t, "title-type") == "subtitle");
        info.Title = MetadataText.Clean(mainTitle?.Value);
        info.Subtitle = MetadataText.Clean(subtitle?.Value);
        info.SortTitle = MetadataText.Clean(namedMeta.GetValueOrDefault("calibre:title_sort"))
            ?? MetadataText.Clean(mainTitle == null ? null : Refinement(refinements, mainTitle, "file-as"));

        AddPeople(metadata, "creator", "aut", refinements, info);
        AddPeople(metadata, "contributor", "ctb", refinements, info);

        info.Publisher = MetadataText.Clean(metadata.Element(XName.Get("publisher", DcNamespace))?.Value);
        info.Description = MetadataText.HtmlToText(metadata.Element(XName.Get("description", DcNamespace))?.Value);
        info.Language = MetadataText.Clean(metadata.Element(XName.Get("language", DcNamespace))?.Value);
        info.PublishedYear = PublicationYear(metadata);
        info.Isbn = FindIsbn(metadata);

        foreach (XElement subject in metadata.Elements(XName.Get("subject", DcNamespace)))
        {
            string text = MetadataText.Clean(subject.Value);
            if (text != null && !info.Subjects.Contains(text, StringComparer.OrdinalIgnoreCase))
            {
                info.Subjects.Add(text);
            }
        }

        // Series: EPUB 3 collections first, then Calibre's EPUB 2 tags. Only collections typed
        // "series", or untyped: Standard Ebooks types its reading lists "set" ("The Guardian's
        // 100 Best Novels"), and those aren't series.
        foreach (XElement collection in collections)
        {
            string type = Refinement(refinements, collection, "collection-type");
            string name = MetadataText.Clean(collection.Value);
            if (name != null && (type == null || type == "series"))
            {
                AddSeries(info, name, MetadataText.ParsePosition(Refinement(refinements, collection, "group-position")));
            }
        }
        string calibreSeries = MetadataText.Clean(namedMeta.GetValueOrDefault("calibre:series"));
        if (calibreSeries != null)
        {
            AddSeries(info, calibreSeries, MetadataText.ParsePosition(namedMeta.GetValueOrDefault("calibre:series_index")));
        }
    }

    // One contributor per role: a person can have several (Standard Ebooks gives an author
    // "ann" and "aut", in that order), and every one counts.
    private static void AddPeople(XElement metadata, string element, string defaultRole,
        Dictionary<string, List<XElement>> refinements, BookFileInfo info)
    {
        foreach (XElement person in metadata.Elements(XName.Get(element, DcNamespace)))
        {
            string name = MetadataText.Clean(person.Value);
            if (name == null)
            {
                continue;
            }
            string sortName = MetadataText.Clean((string)person.Attribute(XName.Get("file-as", OpfNamespace))
                ?? Refinement(refinements, person, "file-as"));
            List<string> roles = Refinements(refinements, person, "role");
            roles.Insert(0, (string)person.Attribute(XName.Get("role", OpfNamespace)));
            roles = roles.Where(r => !string.IsNullOrWhiteSpace(r)).Select(r => r.Trim().ToLowerInvariant()).ToList();
            if (roles.Count == 0)
            {
                roles.Add(defaultRole);
            }
            foreach (string role in roles)
            {
                if (!info.Contributors.Exists(c => c.Role == role && string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase)))
                {
                    info.Contributors.Add(new ContributorInfo { Name = name, SortName = sortName, Role = role });
                }
            }
        }
    }

    private static void AddSeries(BookFileInfo info, string name, double? position)
    {
        if (!info.Series.Exists(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            info.Series.Add(new SeriesInfo { Name = name, Position = position });
        }
    }

    // dc:date, preferring EPUB 2's opf:event="publication" when several are given.
    private static int? PublicationYear(XElement metadata)
    {
        List<XElement> dates = metadata.Elements(XName.Get("date", DcNamespace)).ToList();
        XElement publication = dates.FirstOrDefault(d => (string)d.Attribute(XName.Get("event", OpfNamespace)) == "publication")
            ?? dates.FirstOrDefault(d => d.Attribute(XName.Get("event", OpfNamespace)) == null)
            ?? dates.FirstOrDefault();
        return MetadataText.ParseYear(publication?.Value);
    }

    // An identifier marked as an ISBN first; then any unlabelled identifier that is a valid
    // ISBN (Sigil-made books often have a bare "978-1-938570-34-6"). Other schemes
    // (AMAZON, GOODREADS...) are skipped even when they happen to look like an ISBN-10.
    private static string FindIsbn(XElement metadata)
    {
        string isbn = null;
        string unlabelled = null;
        foreach (XElement identifier in metadata.Elements(XName.Get("identifier", DcNamespace)))
        {
            string scheme = (string)identifier.Attribute(XName.Get("scheme", OpfNamespace));
            string value = identifier.Value.Trim();
            bool labelled = string.Equals(scheme, "ISBN", StringComparison.OrdinalIgnoreCase)
                || value.StartsWith("urn:isbn:", StringComparison.OrdinalIgnoreCase);
            if (labelled)
            {
                isbn = MetadataText.NormalizeIsbn(value);
                if (isbn != null)
                {
                    break;
                }
            }
            else if (scheme == null && unlabelled == null)
            {
                unlabelled = MetadataText.NormalizeIsbn(value);
            }
        }
        return isbn ?? unlabelled;
    }

    private static string Refinement(Dictionary<string, List<XElement>> refinements, XElement element, string property)
    {
        string value = null;
        string id = (string)element.Attribute("id");
        if (id != null && refinements.TryGetValue(id, out List<XElement> list))
        {
            value = list.FirstOrDefault(m => (string)m.Attribute("property") == property)?.Value.Trim();
        }
        return value;
    }

    private static List<string> Refinements(Dictionary<string, List<XElement>> refinements, XElement element, string property)
    {
        List<string> values = new List<string>();
        string id = (string)element.Attribute("id");
        if (id != null && refinements.TryGetValue(id, out List<XElement> list))
        {
            values.AddRange(list.Where(m => (string)m.Attribute("property") == property).Select(m => m.Value.Trim()));
        }
        return values;
    }

    // One resource per spine item, in reading order, sized by its uncompressed bytes.
    private static void ReadSpine(ZipArchive zip, XElement spine, Dictionary<string, XElement> manifestById,
        string opfFolder, BookFileInfo info)
    {
        int index = 0;
        foreach ((string path, _) in SpineItems(spine, manifestById, opfFolder))
        {
            ZipArchiveEntry entry = FindEntry(zip, path);
            info.Resources.Add(new ResourceInfo { Index = index, SizeBytes = entry?.Length ?? 0, EntryName = entry?.FullName ?? path });
            index++;
        }
    }

    // The spine's items in reading order: each one's path inside the zip and whether the
    // manifest says it's an image. An itemref the manifest doesn't know is left out.
    private static List<(string Path, bool Image)> SpineItems(XElement spine, Dictionary<string, XElement> manifestById, string opfFolder)
    {
        List<(string Path, bool Image)> items = new List<(string Path, bool Image)>();
        foreach (XElement itemref in spine?.Elements(XName.Get("itemref", OpfNamespace)) ?? Enumerable.Empty<XElement>())
        {
            string idref = (string)itemref.Attribute("idref");
            if (idref != null && manifestById.TryGetValue(idref, out XElement item))
            {
                string mediaType = (string)item.Attribute("media-type") ?? "";
                bool image = mediaType.StartsWith("image/", StringComparison.OrdinalIgnoreCase)
                    && !mediaType.StartsWith("image/svg", StringComparison.OrdinalIgnoreCase);
                items.Add((ResolvePath(opfFolder, (string)item.Attribute("href")), image));
            }
        }
        return items;
    }

    private static CoverImage FindCover(ZipArchive zip, XElement package, XElement metadata,
        Dictionary<string, XElement> manifestById, string opfFolder)
    {
        List<XElement> items = manifestById.Values.ToList();

        // 1. EPUB 3: <item properties="cover-image">.
        XElement coverItem = items.FirstOrDefault(i => HasProperty(i, "cover-image"));

        // 2. EPUB 2: <meta name="cover" content="manifest-id"> (some tools put the href there).
        if (coverItem == null && metadata != null)
        {
            string coverRef = (string)metadata.Elements(XName.Get("meta", OpfNamespace))
                .FirstOrDefault(m => (string)m.Attribute("name") == "cover")?.Attribute("content");
            if (coverRef != null)
            {
                coverItem = manifestById.GetValueOrDefault(coverRef)
                    ?? items.FirstOrDefault(i => (string)i.Attribute("href") == coverRef);
            }
        }
        if (coverItem != null && !IsImage(coverItem))
        {
            coverItem = null;
        }

        CoverImage cover = coverItem == null ? null : LoadImage(zip, ResolvePath(opfFolder, (string)coverItem.Attribute("href")),
            (string)coverItem.Attribute("media-type"));

        // 3. EPUB 2 guide: <reference type="cover" href="cover.xhtml"> - the first image it shows.
        if (cover == null)
        {
            XElement reference = package.Element(XName.Get("guide", OpfNamespace))?
                .Elements(XName.Get("reference", OpfNamespace))
                .FirstOrDefault(r => string.Equals((string)r.Attribute("type"), "cover", StringComparison.OrdinalIgnoreCase));
            string href = (string)reference?.Attribute("href");
            if (href != null)
            {
                string pagePath = ResolvePath(opfFolder, StripFragment(href));
                cover = LooksLikeImagePath(pagePath) ? LoadImage(zip, pagePath, null) : FirstImageInPage(zip, pagePath);
            }
        }

        // 4. Last resort: a manifest image named like a cover ("cover.png").
        if (cover == null)
        {
            XElement named = items.FirstOrDefault(i => IsImage(i)
                && Path.GetFileNameWithoutExtension((string)i.Attribute("href") ?? "").Contains("cover", StringComparison.OrdinalIgnoreCase));
            if (named != null)
            {
                cover = LoadImage(zip, ResolvePath(opfFolder, (string)named.Attribute("href")), (string)named.Attribute("media-type"));
            }
        }
        return cover;
    }

    private static CoverImage FirstImageInPage(ZipArchive zip, string pagePath)
    {
        CoverImage cover = null;
        XDocument page = null;
        try
        {
            page = LoadXml(zip, pagePath);
        }
        catch (BookFormatException)
        {
            // A broken cover page means no cover, not a broken book.
        }
        if (page != null)
        {
            string pageFolder = pagePath.Contains('/') ? pagePath.Substring(0, pagePath.LastIndexOf('/') + 1) : "";
            foreach (XElement element in page.Descendants())
            {
                // <img src>, or SVG <image xlink:href> / <image href>.
                string src = element.Name.LocalName == "img" ? (string)element.Attribute("src")
                    : element.Name.LocalName == "image"
                        ? (string)element.Attribute(XName.Get("href", "http://www.w3.org/1999/xlink")) ?? (string)element.Attribute("href")
                        : null;
                if (src != null)
                {
                    cover = LoadImage(zip, ResolvePath(pageFolder, StripFragment(src)), null);
                    break;
                }
            }
        }
        return cover;
    }

    private static CoverImage LoadImage(ZipArchive zip, string path, string mediaType)
    {
        CoverImage image = null;
        ZipArchiveEntry entry = FindEntry(zip, path);
        if (entry != null && entry.Length > 0 && entry.Length <= MaxCoverBytes)
        {
            using Stream input = entry.Open();
            using MemoryStream buffer = new MemoryStream((int)entry.Length);
            input.CopyTo(buffer);
            image = new CoverImage { Data = buffer.ToArray(), MediaType = mediaType };
        }
        return image;
    }

    private static bool HasProperty(XElement item, string property)
    {
        string properties = (string)item.Attribute("properties");
        return properties != null && properties.Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains(property);
    }

    private static bool IsImage(XElement item)
    {
        string mediaType = (string)item.Attribute("media-type");
        return mediaType != null ? mediaType.StartsWith("image/", StringComparison.OrdinalIgnoreCase)
            : LooksLikeImagePath((string)item.Attribute("href"));
    }

    private static bool LooksLikeImagePath(string path)
    {
        string extension = Path.GetExtension(path ?? "").ToLowerInvariant();
        return extension is ".jpg" or ".jpeg" or ".png" or ".gif" or ".webp" or ".svg";
    }

    internal static string StripFragment(string href)
    {
        int hash = href.IndexOf('#');
        return hash >= 0 ? href.Substring(0, hash) : href;
    }

    // An href relative to a folder inside the zip: URL-decoded, "./" and "../" resolved.
    public static string ResolvePath(string folder, string href)
    {
        string combined = folder + Uri.UnescapeDataString(href ?? "");
        Stack<string> parts = new Stack<string>();
        foreach (string part in combined.Split('/'))
        {
            if (part == "..")
            {
                if (parts.Count > 0)
                {
                    parts.Pop();
                }
            }
            else if (part.Length > 0 && part != ".")
            {
                parts.Push(part);
            }
        }
        return string.Join('/', parts.Reverse());
    }

    // Exact entry name first; zips made on Windows sometimes differ in case or use '\'.
    internal static ZipArchiveEntry FindEntry(ZipArchive zip, string path)
    {
        ZipArchiveEntry entry = path == null ? null : zip.GetEntry(path);
        if (entry == null && path != null)
        {
            entry = zip.Entries.FirstOrDefault(e => string.Equals(e.FullName.Replace('\\', '/'), path, StringComparison.OrdinalIgnoreCase));
        }
        return entry;
    }

    internal static XDocument LoadXml(ZipArchive zip, string path)
    {
        XDocument document = null;
        ZipArchiveEntry entry = FindEntry(zip, path);
        if (entry != null)
        {
            // No DTDs or external entities: book files are untrusted input.
            XmlReaderSettings settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null };
            using Stream input = entry.Open();
            using XmlReader reader = XmlReader.Create(input, settings);
            try
            {
                document = XDocument.Load(reader);
            }
            catch (XmlException e)
            {
                throw new BookFormatException($"'{path}' isn't well-formed XML.", e);
            }
        }
        return document;
    }
}
