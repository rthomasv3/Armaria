using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace Armaria.UnitTests.Formats;

// PDFs built in memory: empty pages, an optional Info dictionary, and the structures real
// files use (a classic cross-reference table, or object and cross-reference streams; RC4
// password protection). Nothing is ever drawn on the pages.
public static class TestPdfs
{
    // The standard security handler's password padding (PDF 1.7, 7.6.3.3).
    private static readonly byte[] Padding =
    {
        0x28, 0xBF, 0x4E, 0x5E, 0x4E, 0x75, 0x8A, 0x41, 0x64, 0x00, 0x4E, 0x56, 0xFF, 0xFA, 0x01, 0x08,
        0x2E, 0x2E, 0x00, 0xB6, 0xD0, 0x68, 0x3E, 0x80, 0x2F, 0x0C, 0xA9, 0xFE, 0x64, 0x53, 0x69, 0x7A,
    };

    private static readonly byte[] FileId = Convert.FromHexString("0123456789ABCDEF0123456789ABCDEF");

    // A catalog, a page tree and empty pages, with a classic cross-reference table.
    public static byte[] Pdf(int pageCount, string title = null, string author = null)
    {
        return Classic(pageCount, title, author, null);
    }

    // RC4 40-bit (security handler revision 2). With an empty user password anyone can open
    // it (only the owner password is set); otherwise it needs the user password to open.
    public static byte[] Encrypted(int pageCount, string title, string userPassword, string ownerPassword)
    {
        return Classic(pageCount, title, null, new Rc4Security(userPassword, ownerPassword));
    }

    // PDF 1.5's compact layout: every object inside one object stream, found through a
    // cross-reference stream instead of a table.
    public static byte[] WithObjectStreams(int pageCount, string title = null, string author = null)
    {
        List<string> objects = Objects(pageCount, title, author, null);
        int objectStream = objects.Count + 1;
        int xrefStream = objects.Count + 2;

        // The object stream: "number offset" pairs, then the objects themselves.
        StringBuilder bodies = new StringBuilder();
        StringBuilder pairs = new StringBuilder();
        for (int i = 0; i < objects.Count; i++)
        {
            pairs.Append($"{i + 1} {bodies.Length} ");
            bodies.Append(objects[i]).Append('\n');
        }
        string streamContent = pairs.ToString() + bodies;

        MemoryStream pdf = new MemoryStream();
        Write(pdf, "%PDF-1.5\n");
        long objectStreamOffset = pdf.Length;
        Write(pdf, $"{objectStream} 0 obj\n<< /Type /ObjStm /N {objects.Count} /First {pairs.Length} /Length {streamContent.Length} >>\nstream\n");
        Write(pdf, streamContent);
        Write(pdf, "\nendstream\nendobj\n");

        // Cross-reference stream rows: type (1 byte), offset or stream number (4), generation or index (2).
        long xrefOffset = pdf.Length;
        MemoryStream rows = new MemoryStream();
        Row(rows, 0, 0, 0xFFFF);
        for (int i = 0; i < objects.Count; i++)
        {
            Row(rows, 2, objectStream, i);
        }
        Row(rows, 1, objectStreamOffset, 0);
        Row(rows, 1, xrefOffset, 0);
        string info = title != null || author != null ? $" /Info {objects.Count} 0 R" : "";
        Write(pdf, $"{xrefStream} 0 obj\n<< /Type /XRef /Size {xrefStream + 1} /W [1 4 2] /Root 1 0 R{info} /Length {rows.Length} >>\nstream\n");
        rows.WriteTo(pdf);
        Write(pdf, $"\nendstream\nendobj\nstartxref\n{xrefOffset}\n%%EOF\n");
        return pdf.ToArray();
    }

    private static byte[] Classic(int pageCount, string title, string author, Rc4Security security)
    {
        List<string> objects = Objects(pageCount, title, author, security);
        int encrypt = 0;
        if (security != null)
        {
            objects.Add($"<< /Filter /Standard /V 1 /R 2 /O <{Convert.ToHexString(security.O)}> /U <{Convert.ToHexString(security.U)}> /P {Rc4Security.Permissions} >>");
            encrypt = objects.Count;
        }

        StringBuilder pdf = new StringBuilder("%PDF-1.4\n");
        int[] offsets = new int[objects.Count + 1];
        for (int i = 0; i < objects.Count; i++)
        {
            offsets[i + 1] = pdf.Length;
            pdf.Append($"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }
        int xref = pdf.Length;
        pdf.Append($"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
        for (int i = 1; i <= objects.Count; i++)
        {
            pdf.Append($"{offsets[i]:0000000000} 00000 n \n");
        }
        int infoObject = 3 + pageCount;
        string info = title != null || author != null ? $" /Info {infoObject} 0 R" : "";
        string encryption = security != null
            ? $" /Encrypt {encrypt} 0 R /ID [<{Convert.ToHexString(FileId)}> <{Convert.ToHexString(FileId)}>]"
            : "";
        pdf.Append($"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R{info}{encryption} >>\nstartxref\n{xref}\n%%EOF\n");
        return Encoding.Latin1.GetBytes(pdf.ToString());
    }

    // Object 1 is the catalog, 2 the page tree, then the pages, then the Info dictionary.
    private static List<string> Objects(int pageCount, string title, string author, Rc4Security security)
    {
        List<string> objects = new List<string> { "<< /Type /Catalog /Pages 2 0 R >>" };
        string kids = string.Join(" ", Enumerable.Range(3, pageCount).Select(n => $"{n} 0 R"));
        objects.Add($"<< /Type /Pages /Kids [{kids}] /Count {pageCount} >>");
        for (int i = 0; i < pageCount; i++)
        {
            objects.Add("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 240 340] >>");
        }
        if (title != null || author != null)
        {
            int number = objects.Count + 1;
            string entries = (title != null ? $" /Title {String(title, number, security)}" : "")
                + (author != null ? $" /Author {String(author, number, security)}" : "");
            objects.Add($"<<{entries} >>");
        }
        return objects;
    }

    // A string as hex, encrypted with its object's key when the file is encrypted.
    private static string String(string text, int objectNumber, Rc4Security security)
    {
        byte[] bytes = Encoding.Latin1.GetBytes(text);
        return $"<{Convert.ToHexString(security == null ? bytes : security.EncryptString(bytes, objectNumber))}>";
    }

    private static void Row(Stream stream, int type, long field2, int field3)
    {
        stream.WriteByte((byte)type);
        stream.WriteByte((byte)(field2 >> 24));
        stream.WriteByte((byte)(field2 >> 16));
        stream.WriteByte((byte)(field2 >> 8));
        stream.WriteByte((byte)field2);
        stream.WriteByte((byte)(field3 >> 8));
        stream.WriteByte((byte)field3);
    }

    private static void Write(Stream stream, string text)
    {
        stream.Write(Encoding.Latin1.GetBytes(text));
    }

    // The standard security handler, revision 2 (PDF 1.7, algorithms 1, 2, 3 and 4).
    private sealed class Rc4Security
    {
        public const int Permissions = -4;

        private readonly byte[] _key;

        public byte[] O { get; }
        public byte[] U { get; }

        public Rc4Security(string userPassword, string ownerPassword)
        {
            byte[] user = Pad(userPassword);
            O = Rc4(MD5.HashData(Pad(ownerPassword)).AsSpan(0, 5).ToArray(), user);
            byte[] permissions = BitConverter.GetBytes(Permissions);
            _key = MD5.HashData([.. user, .. O, .. permissions, .. FileId]).AsSpan(0, 5).ToArray();
            U = Rc4(_key, Padding);
        }

        public byte[] EncryptString(byte[] data, int objectNumber)
        {
            byte[] objectKey = MD5.HashData([.. _key, (byte)objectNumber, (byte)(objectNumber >> 8), (byte)(objectNumber >> 16), 0, 0])
                .AsSpan(0, 10).ToArray();
            return Rc4(objectKey, data);
        }

        private static byte[] Pad(string password)
        {
            byte[] bytes = Encoding.Latin1.GetBytes(password ?? "");
            return [.. bytes.Take(32), .. Padding.Take(32 - Math.Min(32, bytes.Length))];
        }

        private static byte[] Rc4(byte[] key, byte[] data)
        {
            byte[] s = Enumerable.Range(0, 256).Select(i => (byte)i).ToArray();
            for (int i = 0, j = 0; i < 256; i++)
            {
                j = (j + s[i] + key[i % key.Length]) & 0xFF;
                (s[i], s[j]) = (s[j], s[i]);
            }
            byte[] output = new byte[data.Length];
            for (int n = 0, i = 0, j = 0; n < data.Length; n++)
            {
                i = (i + 1) & 0xFF;
                j = (j + s[i]) & 0xFF;
                (s[i], s[j]) = (s[j], s[i]);
                output[n] = (byte)(data[n] ^ s[(s[i] + s[j]) & 0xFF]);
            }
            return output;
        }
    }
}
