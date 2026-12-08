using System.Collections.Generic;
using System.IO;
using System.Xml.Linq;
using Armaria.Server.DataAccess.Abstractions;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Formats.Epub;
using Armaria.Server.Positions;
using Armaria.Server.Services.Abstractions;
using Armaria.Server.Services.Models;
using Armaria.Server.Storage.Abstractions;

namespace Armaria.Server.Services;

public sealed class KoReaderConverter : IKoReaderConverter
{
    // Parsed chapters kept: a reader's open book needs its current one again on every
    // push, pull and re-check.
    private const int CachedChapters = 16;

    private readonly IKoSyncRepository _koSync;
    private readonly IFileSystem _fileSystem;
    private readonly object _lock = new object();
    // Most recently used last; null for a chapter that wouldn't parse.
    private readonly LinkedList<(string Key, XDocument Chapter)> _chapters = new LinkedList<(string, XDocument)>();

    public KoReaderConverter(IKoSyncRepository koSync, IFileSystem fileSystem)
    {
        _koSync = koSync;
        _fileSystem = fileSystem;
    }

    public KoReaderPlace FromKoReader(long fileId, string xpointer)
    {
        XPointer pointer = XPointer.Parse(xpointer);
        EpubFileData epub = pointer == null ? null : _koSync.GetEpub(fileId);
        if (epub == null || pointer.Fragment > epub.Chapters.Count)
        {
            return null;
        }
        int index = pointer.Fragment - 1;
        KoReaderPlace place = new KoReaderPlace { ResourceIndex = index };
        XDocument chapter = Chapter(epub, index);
        double? progression = chapter == null ? null : EpubPositions.Progression(chapter, pointer);
        if (progression != null)
        {
            place.Progression = progression.Value;
            place.Cfi = EpubPositions.ToCfi(chapter, index, pointer);
        }
        return place;
    }

    public string ToKoReader(long fileId, int resourceIndex, string cfi)
    {
        EpubFileData epub = _koSync.GetEpub(fileId);
        if (epub == null || resourceIndex < 0 || resourceIndex >= epub.Chapters.Count)
        {
            return null;
        }
        XDocument chapter = Chapter(epub, resourceIndex);
        return chapter == null
            ? XPointer.ChapterStart(resourceIndex + 1).Format(_ => 1, 1)
            : EpubPositions.ToXPointer(chapter, resourceIndex, cfi);
    }

    // The chapter's DOM, from the cache or the file; null when it can't be read.
    private XDocument Chapter(EpubFileData epub, int index)
    {
        string key = $"{epub.Sha256}:{index}";
        lock (_lock)
        {
            for (LinkedListNode<(string Key, XDocument Chapter)> node = _chapters.First; node != null; node = node.Next)
            {
                if (node.Value.Key == key)
                {
                    _chapters.Remove(node);
                    _chapters.AddLast(node);
                    return node.Value.Chapter;
                }
            }
        }

        XDocument chapter = null;
        string path = BookService.InLibrary(epub.LibraryRoot, epub.RelativePath);
        if (path != null && _fileSystem.FileExists(path))
        {
            try
            {
                using Stream stream = _fileSystem.OpenRead(path);
                chapter = EpubChapter.Load(stream, epub.Chapters[index]);
            }
            catch (IOException)
            {
                chapter = null;
            }
        }
        lock (_lock)
        {
            _chapters.AddLast((key, chapter));
            while (_chapters.Count > CachedChapters)
            {
                _chapters.RemoveFirst();
            }
        }
        return chapter;
    }
}
