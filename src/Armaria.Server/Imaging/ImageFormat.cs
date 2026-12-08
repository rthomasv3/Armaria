namespace Armaria.Server.Imaging;

// What an image file is, from its first bytes (never its name or a Content-Type header).
public enum ImageKind
{
    Other,
    Jpeg,
    Png,
    WebP,
    // AVIF and HEIC (ISO base media "ftyp" boxes): Skia can't decode them.
    AvifOrHeic,
}

public static class ImageFormat
{
    public static ImageKind Identify(byte[] data)
    {
        ImageKind kind = ImageKind.Other;
        if (data != null && data.Length >= 12)
        {
            if (data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF)
            {
                kind = ImageKind.Jpeg;
            }
            else if (data[0] == 0x89 && data[1] == (byte)'P' && data[2] == (byte)'N' && data[3] == (byte)'G')
            {
                kind = ImageKind.Png;
            }
            else if (Ascii(data, 0, "RIFF") && Ascii(data, 8, "WEBP"))
            {
                kind = ImageKind.WebP;
            }
            else if (Ascii(data, 4, "ftyp"))
            {
                string brand = System.Text.Encoding.ASCII.GetString(data, 8, 4);
                if (brand == "avif" || brand == "avis" || brand == "heic" || brand == "heix" || brand == "hevc"
                    || brand == "hevx" || brand == "heim" || brand == "heis" || brand == "mif1" || brand == "msf1")
                {
                    kind = ImageKind.AvifOrHeic;
                }
            }
        }
        return kind;
    }

    // For serving an image whose bytes we hold (an embedded cover's preview).
    public static string ContentType(ImageKind kind)
    {
        return kind switch
        {
            ImageKind.Jpeg => "image/jpeg",
            ImageKind.Png => "image/png",
            ImageKind.WebP => "image/webp",
            _ => "application/octet-stream",
        };
    }

    private static bool Ascii(byte[] data, int offset, string text)
    {
        bool matches = data.Length >= offset + text.Length;
        for (int i = 0; matches && i < text.Length; i++)
        {
            matches = data[offset + i] == (byte)text[i];
        }
        return matches;
    }
}
