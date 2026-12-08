using System;
using System.Globalization;
using Armaria.Server.DataAccess.Data;

namespace Armaria.Server.Services;

// KOReader's progress strings: an
// EPUB's xpointer is kept as it is, at its chapter (DocFragment[N] is spine item N-1,
// exactly; KoReaderConverter works out how far through); a MOBI's is kept, placed by
// KOReader's percentage; a PDF's or CBZ's is a page number from 1. Going back, a web reader
// place in an EPUB is the converter's (this gives its chapter start, always safe for a real
// N, when there's no CFI), a page is its number, a MOBI's is nothing.
public static class KoReaderPositions
{
    private const string Fragment = "/body/DocFragment[";

    // The place a pushed string stands for in a file of this format with `resourceCount`
    // resources (0 = not known yet); false for one that doesn't fit (another format's, a
    // chapter or page past the end, junk).
    public static bool TryParse(FileFormat format, int resourceCount, string progress, out int resourceIndex, out string anchor)
    {
        resourceIndex = 0;
        anchor = null;
        bool parsed = false;
        if (string.IsNullOrEmpty(progress) || progress.Length > ProgressService.MaxAnchor)
        {
            return false;
        }
        switch (format)
        {
            case FileFormat.Epub:
                int? fragment = FragmentNumber(progress);
                if (fragment != null && (resourceCount == 0 || fragment.Value <= resourceCount))
                {
                    resourceIndex = fragment.Value - 1;
                    anchor = progress;
                    parsed = true;
                }
                break;
            case FileFormat.Mobi:
                parsed = progress[0] == '/';
                anchor = parsed ? progress : null;
                break;
            case FileFormat.Pdf:
            case FileFormat.Cbz:
                if (int.TryParse(progress, NumberStyles.None, CultureInfo.InvariantCulture, out int page)
                    && page >= 1 && (resourceCount == 0 || page <= resourceCount))
                {
                    resourceIndex = page - 1;
                    parsed = true;
                }
                break;
        }
        return parsed;
    }

    // What a stored place is to KOReader reading `file`: a KOReader string in that file as
    // it is; a web reader place in an EPUB as its chapter start, in a PDF or CBZ as its page.
    // Null for a place in another file of the edition or in a MOBI, and for AZW3.
    public static string Format(KoSyncFileData file, PositionData position)
    {
        string text = null;
        if (position.FileId == file.FileId)
        {
            if (position.AnchorKind == AnchorKind.KoReaderXPointer)
            {
                text = position.Anchor;
            }
            else if (file.Format == FileFormat.Epub)
            {
                text = $"{Fragment}{(position.ResourceIndex + 1).ToString(CultureInfo.InvariantCulture)}].0";
            }
            else if (file.Format == FileFormat.Pdf || file.Format == FileFormat.Cbz)
            {
                text = (position.ResourceIndex + 1).ToString(CultureInfo.InvariantCulture);
            }
        }
        return text;
    }

    // N from "/body/DocFragment[N]..." (1 or more), else null.
    private static int? FragmentNumber(string progress)
    {
        int? number = null;
        if (progress.StartsWith(Fragment, StringComparison.Ordinal))
        {
            int end = progress.IndexOf(']', Fragment.Length);
            if (end > Fragment.Length
                && int.TryParse(progress.AsSpan(Fragment.Length, end - Fragment.Length), NumberStyles.None, CultureInfo.InvariantCulture, out int n)
                && n >= 1)
            {
                number = n;
            }
        }
        return number;
    }
}
