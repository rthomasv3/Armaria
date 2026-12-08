using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace Armaria.Server.Formats.Epub;

// One spine item's XHTML as a DOM the way a reader sees it: every whitespace text node kept
// (positions count them), HTML's named entities (&nbsp;, &eacute;) resolved as the XHTML
// DTD would, no DTD or external entity ever loaded. Null when the entry is missing, too big
// or not well-formed.
public static partial class EpubChapter
{
    // No real chapter is near this; a zip claiming one is broken or hostile.
    private const long MaxBytes = 32 * 1024 * 1024;

    public static XDocument Load(Stream epub, string entryName)
    {
        XDocument chapter = null;
        try
        {
            using ZipArchive zip = new ZipArchive(epub, ZipArchiveMode.Read, leaveOpen: true);
            ZipArchiveEntry entry = zip.GetEntry(entryName)
                ?? zip.Entries.FirstOrDefault(e => string.Equals(e.FullName.Replace('\\', '/'), entryName, StringComparison.OrdinalIgnoreCase));
            if (entry != null && entry.Length <= MaxBytes)
            {
                string text;
                using (StreamReader reader = new StreamReader(entry.Open(), Encoding.UTF8, detectEncodingFromByteOrderMarks: true))
                {
                    text = reader.ReadToEnd();
                }
                chapter = Parse(text);
            }
        }
        catch (InvalidDataException)
        {
            chapter = null;
        }
        return chapter;
    }

    public static XDocument Parse(string xhtml)
    {
        XDocument document = null;
        XmlReaderSettings settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null };
        try
        {
            using XmlReader reader = XmlReader.Create(new StringReader(ResolveEntities(xhtml)), settings);
            document = XDocument.Load(reader, LoadOptions.PreserveWhitespace);
        }
        catch (XmlException)
        {
            document = null;
        }
        return document;
    }

    // HTML's named entities as numeric references (XML's own five stay as they are), and a
    // bare "&" that starts no reference escaped, as a lenient reader takes it.
    private static string ResolveEntities(string xhtml)
    {
        xhtml = BareAmpersand().Replace(xhtml, "&amp;");
        return NamedEntity().Replace(xhtml, match =>
        {
            string name = match.Groups[1].Value;
            if (name is "amp" or "lt" or "gt" or "quot" or "apos")
            {
                return match.Value;
            }
            string decoded = WebUtility.HtmlDecode(match.Value);
            return decoded == match.Value ? match.Value : string.Concat(decoded.EnumerateRunes().Select(r => $"&#{r.Value};"));
        });
    }

    [GeneratedRegex("&([A-Za-z][A-Za-z0-9]{1,31});")]
    private static partial Regex NamedEntity();

    [GeneratedRegex("&(?!#[0-9]{1,7};|#[xX][0-9A-Fa-f]{1,6};|[A-Za-z][A-Za-z0-9]{1,31};)")]
    private static partial Regex BareAmpersand();
}
