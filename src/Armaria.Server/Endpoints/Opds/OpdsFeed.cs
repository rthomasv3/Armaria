using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Xml;
using Microsoft.AspNetCore.Http;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Scanning;
using Armaria.Server.Services;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Endpoints.Opds;

// One OPDS 1.2 feed (Atom), written as it's built: the header and links first, then the
// entries, then ToResult. Links are root-relative ("/opds/..."), so they follow whatever
// address the app reached the server at. Navigation feeds list other feeds; acquisition
// feeds list books, each with a download link per file.
internal sealed class OpdsFeed
{
    public const string NavigationType = "application/atom+xml;profile=opds-catalog;kind=navigation";
    public const string AcquisitionType = "application/atom+xml;profile=opds-catalog;kind=acquisition";
    public const string OpenSearchType = "application/opensearchdescription+xml";
    private const string Atom = "http://www.w3.org/2005/Atom";
    private const string Opds = "http://opds-spec.org/2010/catalog";
    private const string DublinCore = "http://purl.org/dc/terms/";
    private const string PageStreaming = "http://vaemendis.net/opds-pse/ns";
    public const string StreamRel = "http://vaemendis.net/opds-pse/stream";

    private readonly StringBuilder _text = new StringBuilder();
    private readonly XmlWriter _xml;
    private readonly string _type;
    private readonly string _updated;

    public OpdsFeed(string self, string title, bool acquisition, DateTimeOffset now)
    {
        _type = acquisition ? AcquisitionType : NavigationType;
        _updated = Time(now.ToUnixTimeMilliseconds());
        _xml = XmlWriter.Create(new StringWriter(_text, CultureInfo.InvariantCulture),
            new XmlWriterSettings { Indent = true, Encoding = Encoding.UTF8 });
        _xml.WriteStartDocument();
        _xml.WriteStartElement("feed", Atom);
        _xml.WriteAttributeString("xmlns", "opds", null, Opds);
        _xml.WriteAttributeString("xmlns", "dc", null, DublinCore);
        _xml.WriteAttributeString("xmlns", "pse", null, PageStreaming);
        _xml.WriteElementString("id", Atom, $"urn:armaria:opds:{self}");
        _xml.WriteElementString("title", Atom, title);
        _xml.WriteElementString("updated", Atom, _updated);
        _xml.WriteStartElement("author", Atom);
        _xml.WriteElementString("name", Atom, "Armaria");
        _xml.WriteEndElement();
        Link("self", self, _type);
        Link("start", OpdsEndpoints.Root, NavigationType);
        Link("search", OpdsEndpoints.SearchDescription, OpenSearchType);
        Link("search", OpdsEndpoints.SearchTemplate, AcquisitionType);
    }

    // Paging: the links to the slices before and after this one (page numbers from 1).
    public void Pages(string self, int page, bool more)
    {
        if (page > 1)
        {
            Link("previous", WithPage(self, page - 1), _type);
        }
        if (more)
        {
            Link("next", WithPage(self, page + 1), _type);
        }
    }

    public static string WithPage(string href, int page)
    {
        return page <= 1 ? href : $"{href}{(href.Contains('?') ? '&' : '?')}page={page}";
    }

    // An entry that opens another feed: a library, an author, a series.
    public void Navigation(string title, string href, string content, bool acquisition)
    {
        _xml.WriteStartElement("entry", Atom);
        _xml.WriteElementString("title", Atom, title);
        _xml.WriteElementString("id", Atom, $"urn:armaria:opds:{href}");
        _xml.WriteElementString("updated", Atom, _updated);
        if (content != null)
        {
            Content(content);
        }
        Link("subsection", href, acquisition ? AcquisitionType : NavigationType);
        _xml.WriteEndElement();
    }

    // A book: title, authors, series line and description, cover, a download link per file
    // ("Standard – EPUB") and a page-streaming link per CBZ. `files` are the ones this
    // reader may get (KOReader's leave out AZW3).
    public void Book(BookSummaryData book, BookEntryData entry, IReadOnlyList<EntryFileData> files, string title = null)
    {
        _xml.WriteStartElement("entry", Atom);
        _xml.WriteElementString("title", Atom, title ?? book.Title);
        _xml.WriteElementString("id", Atom, $"urn:armaria:book:{book.Id}");
        _xml.WriteElementString("updated", Atom, entry == null ? _updated : Time(entry.UpdatedAt));
        foreach (string author in book.Authors)
        {
            _xml.WriteStartElement("author", Atom);
            _xml.WriteElementString("name", Atom, author);
            _xml.WriteEndElement();
        }
        string summary = Summary(book, entry?.Description);
        if (summary != null)
        {
            _xml.WriteStartElement("summary", Atom);
            _xml.WriteAttributeString("type", "text");
            _xml.WriteString(summary);
            _xml.WriteEndElement();
        }
        if (book.CoverPublicId != null)
        {
            Link("http://opds-spec.org/image", CoverEndpoints.Url(book.CoverPublicId, CoverSize.Medium), "image/jpeg");
            Link("http://opds-spec.org/image/thumbnail", CoverEndpoints.Url(book.CoverPublicId, CoverSize.Small), "image/jpeg");
        }
        foreach (EntryFileData file in files)
        {
            _xml.WriteStartElement("link", Atom);
            _xml.WriteAttributeString("rel", "http://opds-spec.org/acquisition");
            _xml.WriteAttributeString("href", OpdsEndpoints.FileHref(book.Id, file.FileId));
            _xml.WriteAttributeString("type", BookService.ContentType(file.Format));
            _xml.WriteAttributeString("title", $"{file.EditionName} – {FormatName(file.Format)}");
            _xml.WriteAttributeString("length", file.SizeBytes.ToString(CultureInfo.InvariantCulture));
            _xml.WriteEndElement();
        }
        foreach (EntryFileData file in files)
        {
            if (FileClassifier.ReadsAsPages(file.Format, file.LibraryType) && file.ResourceCount > 0)
            {
                Stream(book.Id, file);
            }
        }
        _xml.WriteEndElement();
    }

    // OPDS-PSE 1.2: pages by index ({pageNumber} from 0) at the reader's width, with the
    // page count and, while the book is in progress in this file, the page to resume from
    // (pse:lastRead counts from 1).
    private void Stream(long bookId, EntryFileData file)
    {
        _xml.WriteStartElement("link", Atom);
        _xml.WriteAttributeString("rel", StreamRel);
        _xml.WriteAttributeString("href", OpdsEndpoints.PageTemplate(bookId, file.FileId));
        _xml.WriteAttributeString("type", "image/jpeg");
        _xml.WriteAttributeString("title", $"{file.EditionName} – Stream");
        _xml.WriteAttributeString("count", PageStreaming, file.ResourceCount.ToString(CultureInfo.InvariantCulture));
        if (file.LastReadPage != null && file.LastReadAt != null)
        {
            _xml.WriteAttributeString("lastRead", PageStreaming, (file.LastReadPage.Value + 1).ToString(CultureInfo.InvariantCulture));
            _xml.WriteAttributeString("lastReadDate", PageStreaming, Time(file.LastReadAt.Value));
        }
        _xml.WriteEndElement();
    }

    public IResult ToResult()
    {
        _xml.WriteEndElement();
        _xml.WriteEndDocument();
        _xml.Flush();
        // StringWriter reports UTF-16; the response is UTF-8.
        string text = _text.ToString().Replace("encoding=\"utf-16\"", "encoding=\"utf-8\"", StringComparison.Ordinal);
        return Results.Text(text, _type + ";charset=utf-8", Encoding.UTF8);
    }

    public static string FormatName(FileFormat format)
    {
        return format switch
        {
            FileFormat.Epub => "EPUB",
            FileFormat.Azw3 => "AZW3",
            FileFormat.Mobi => "MOBI",
            FileFormat.Pdf => "PDF",
            FileFormat.Cbz => "CBZ",
            _ => format.ToString().ToUpperInvariant(),
        };
    }

    // "The Stormlight Archive #3", then the description.
    private static string Summary(BookSummaryData book, string description)
    {
        List<string> parts = new List<string>();
        if (book.Series.Count > 0)
        {
            SeriesEntryData series = book.Series[0];
            parts.Add(series.Position == null
                ? series.Name
                : $"{series.Name} #{series.Position.Value.ToString("0.##", CultureInfo.InvariantCulture)}");
        }
        if (!string.IsNullOrWhiteSpace(description))
        {
            parts.Add(description.Trim());
        }
        return parts.Count == 0 ? null : string.Join("\n\n", parts);
    }

    private void Content(string text)
    {
        _xml.WriteStartElement("content", Atom);
        _xml.WriteAttributeString("type", "text");
        _xml.WriteString(text);
        _xml.WriteEndElement();
    }

    private void Link(string rel, string href, string type)
    {
        _xml.WriteStartElement("link", Atom);
        _xml.WriteAttributeString("rel", rel);
        _xml.WriteAttributeString("href", href);
        _xml.WriteAttributeString("type", type);
        _xml.WriteEndElement();
    }

    private static string Time(long ms)
    {
        return DateTimeOffset.FromUnixTimeMilliseconds(ms).UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
    }
}
