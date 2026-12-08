using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using Armaria.Server.DataAccess.Abstractions;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Formats.Models;
using Armaria.Server.Live;
using Armaria.Server.Logging.Abstractions;
using Armaria.Server.Scanning.Models;
using Armaria.Server.Services;
using Armaria.Server.Services.Abstractions;
using Armaria.Server.Services.Models;
using Armaria.Server.Storage.Abstractions;

namespace Armaria.Server.Scanning;

// One scan of one library: walk the folder, match what's there to the database, then
// make the books match the naming convention. Books and Comics libraries scan the same
// way; only what's listed, how files group into books (BookGrouper / ComicGrouper) and, for
// comics, placing each book in its series edition differ. Not thread-safe: one scan at a
// time per library.
public sealed class LibraryScanner : ILibraryScanner
{
    // How long a missing file keeps its rows (and progress), in case it comes back.
    public static readonly TimeSpan MissingGrace = TimeSpan.FromDays(7);

    private readonly IFileSystem _files;
    private readonly IScanRepository _scans;
    private readonly IImportService _imports;
    private readonly ScanProblemLog _problems;
    private readonly ILogService _log;
    private readonly TimeProvider _time;
    private readonly ILiveHints _hints;

    public LibraryScanner(IFileSystem files, IScanRepository scans, IImportService imports, ScanProblemLog problems,
        ILogService log, TimeProvider time, ILiveHints hints)
    {
        _hints = hints;
        _files = files;
        _scans = scans;
        _imports = imports;
        _problems = problems;
        _log = log;
        _time = time;
    }

    public ScanSummary Scan(LibraryData library, CancellationToken stopping)
    {
        Stopwatch watch = Stopwatch.StartNew();
        WalkResult walk = new LibraryWalker(_files).Walk(library.RootPath, library.Type);
        ScanSummary summary = new ScanSummary { Status = walk.Status };
        if (walk.Status == WalkStatus.Complete)
        {
            ScanRun run = new ScanRun(library, _scans.GetStoredFiles(library.Id), summary, stopping);
            MatchFiles(run, walk);
            if (!stopping.IsCancellationRequested)
            {
                MarkMissing(run);
                List<FoundBook> books = library.Type == LibraryType.Comics
                    ? ComicGrouper.Group(run.Readable, file => ComicInfoFor(run, file))
                    : BookGrouper.Group(run.Readable);
                Regroup(run, books);
            }
            if (stopping.IsCancellationRequested)
            {
                summary.Status = WalkStatus.Cancelled;
            }
            else
            {
                // Only after a complete walk: an offline share never marks files missing, so
                // its books are never removed while it's away.
                RemovedFilesData removed = _scans.RemoveMissingSince(library.Id, (_time.GetUtcNow() - MissingGrace).ToUnixTimeMilliseconds());
                summary.RemovedMissing = removed.Count;
                _hints.BooksUpdated(removed.BookIds);
                List<long> deleted = _scans.DeleteEmptyEditionsAndBooks(library.Id);
                summary.RemovedBooks = deleted.Count;
                _hints.BooksRemoved(deleted);
                _scans.DeleteUnusedNames(library.Id);
            }
        }
        summary.DurationMs = watch.ElapsedMilliseconds;
        LogSummary(library, summary);
        return summary;
    }

    // Step 1: every found file is unchanged, changed in place, moved, new, or unreadable.
    private void MatchFiles(ScanRun run, WalkResult walk)
    {
        foreach (FoundFile found in walk.Files)
        {
            run.FoundPaths.Add(found.RelativePath);
        }

        foreach (FoundFile found in walk.Files)
        {
            if (run.Stopping.IsCancellationRequested)
            {
                break;
            }
            if (found.Kind == FoundFileKind.Unsupported)
            {
                Problem(run, found, found.Problem);
            }
            else if (run.ByPath.TryGetValue(found.RelativePath, out ScannedFileData stored))
            {
                run.Seen.Add(stored.Id);
                MatchKnownPath(run, found, stored);
            }
            else if (!_problems.IsReported(run.Library.Id, found.RelativePath, found.SizeBytes, found.ModifiedAt))
            {
                MatchNewPath(run, found);
            }
        }
    }

    private void MatchKnownPath(ScanRun run, FoundFile found, ScannedFileData stored)
    {
        if (stored.SizeBytes == found.SizeBytes && stored.ModifiedAt == found.ModifiedAt)
        {
            if (stored.MissingSince != null)
            {
                _scans.MarkPresent(stored.Id);
                run.Summary.Returned++;
                Updated(stored);
            }
            Place(run, found, stored, null);
        }
        else if (!_problems.IsReported(run.Library.Id, found.RelativePath, found.SizeBytes, found.ModifiedAt))
        {
            FileRead read = Read(run.Library, found.RelativePath);
            if (read.Status == ImportStatus.Imported)
            {
                ChangedFileData change = new ChangedFileData
                {
                    StoredFileId = stored.Id,
                    Sha256 = read.Hashes.Sha256,
                    KoreaderMd5 = read.Hashes.KoreaderMd5,
                    SizeBytes = read.Details.SizeBytes,
                    ModifiedAt = read.Details.ModifiedAt,
                    Format = read.Info.Format,
                };
                foreach (ResourceInfo resource in read.Info.Resources)
                {
                    change.Resources.Add(new StoredFileResourceData
                    {
                        ResourceIndex = resource.Index,
                        SizeBytes = resource.SizeBytes,
                        EntryName = resource.EntryName,
                        Width = resource.Width,
                        Height = resource.Height,
                        DoublePage = resource.DoublePage,
                    });
                }
                _scans.UpdateChangedFile(change);
                run.Summary.Changed++;
                Updated(stored);
                _log.Debug($"Changed in place: \"{found.RelativePath}\"");
                Place(run, found, stored, null);
                run.Touched.Add(found.RelativePath);
            }
            else if (read.Status != ImportStatus.Missing)
            {
                // Kept (as missing) for 7 days, in case it gets fixed.
                if (stored.MissingSince == null)
                {
                    _scans.MarkMissing(stored.Id, Now());
                    run.Summary.NowMissing++;
                    Updated(stored);
                }
                Problem(run, found, ProblemText(read));
            }
        }
    }

    private void MatchNewPath(ScanRun run, FoundFile found)
    {
        FileRead read = Read(run.Library, found.RelativePath);
        if (read.Status == ImportStatus.Imported)
        {
            // A known file whose old path is gone has moved; one whose path is still there
            // is the original of a copy, and the copy is a book of its own.
            ScannedFileData moved = null;
            foreach (ScannedFileData candidate in run.BySha256.GetValueOrDefault(read.Hashes.Sha256) ?? new List<ScannedFileData>())
            {
                if (moved == null && !run.FoundPaths.Contains(candidate.RelativePath) && !run.Seen.Contains(candidate.Id))
                {
                    moved = candidate;
                }
            }

            if (moved != null)
            {
                _scans.MoveStoredFile(moved.Id, found.RelativePath, read.Details.SizeBytes, read.Details.ModifiedAt);
                _log.Debug($"Moved: \"{moved.RelativePath}\" to \"{found.RelativePath}\"");
                run.Seen.Add(moved.Id);
                run.Summary.Moved++;
                Updated(moved);
                moved.RelativePath = found.RelativePath;
                Place(run, found, moved, null);
                run.Touched.Add(found.RelativePath);
            }
            else
            {
                // Held until regrouping: keep the small cover record, not the image.
                _imports.StoreCover(read);
                Place(run, found, null, read);
            }
        }
        else if (read.Status != ImportStatus.Missing)
        {
            Problem(run, found, ProblemText(read));
        }
    }

    private void MarkMissing(ScanRun run)
    {
        foreach (ScannedFileData stored in run.Stored)
        {
            if (!run.Seen.Contains(stored.Id) && stored.MissingSince == null)
            {
                _scans.MarkMissing(stored.Id, Now());
                _log.Debug($"Missing: \"{stored.RelativePath}\"");
                run.Summary.NowMissing++;
                Updated(stored);
            }
        }
    }

    // Step 2: each found book keeps the existing book holding most of its files; files in
    // the wrong book or edition, and new files, are imported into their place.
    private void Regroup(ScanRun run, List<FoundBook> books)
    {
        Dictionary<FoundBook, long> anchors = PickAnchors(run, books);
        List<ComicBookPlacement> placements = new List<ComicBookPlacement>();
        foreach (FoundBook book in books)
        {
            long? bookId = anchors.TryGetValue(book, out long anchor) ? anchor : null;
            // An existing comic whose files moved, changed or were regrouped may now belong
            // in another series edition or under other numbers.
            bool replace = false;
            foreach (FoundEdition edition in book.Editions)
            {
                long? editionId = bookId == null ? null : run.FindEdition(bookId.Value, edition.Name);
                foreach (FoundFile file in edition.Files)
                {
                    if (run.Stopping.IsCancellationRequested)
                    {
                        return;
                    }
                    Placement placement = run.Placements[file.RelativePath];
                    ScannedFileData stored = placement.Stored;
                    bool inPlace = stored != null && editionId != null && stored.Uses.Exists(u => u.EditionId == editionId.Value);
                    replace = replace || !inPlace || run.Touched.Contains(file.RelativePath);
                    if (!inPlace)
                    {
                        ImportedIds ids = ImportInto(run, file, placement, bookId, editionId, edition.Name, book.Comic);
                        if (ids != null)
                        {
                            bookId = ids.BookId;
                            editionId = ids.EditionId;
                            run.AddEdition(ids.BookId, edition.Name, ids.EditionId);
                        }
                    }
                }
            }
            if (book.Comic != null && replace && anchors.ContainsKey(book))
            {
                placements.Add(new ComicBookPlacement { BookId = anchor, Placement = ComicPlacement(book.Comic) });
            }
        }
        if (placements.Count > 0)
        {
            _hints.BooksUpdated(_scans.PlaceComics(run.Library.Id, placements));
        }
    }

    private static ComicPlacementData ComicPlacement(ComicName name)
    {
        return new ComicPlacementData
        {
            SeriesName = name.Series,
            SeriesSortName = MetadataRules.SortTitle(name.Series, null),
            SeriesEditionName = name.SeriesEdition,
            VolumeNumber = name.VolumeNumber,
            VolumeKind = name.VolumeKind,
            ChapterNumber = name.ChapterNumber,
        };
    }

    // ComicInfo's names for a file whose path can't place it alone: from the read of a new
    // file, else read again (only ComicInfo.xml) from a known one.
    private ComicInfoNames ComicInfoFor(ScanRun run, FoundFile file)
    {
        ComicInfoNames names = null;
        FileRead read = run.Placements[file.RelativePath].Read;
        if (read != null)
        {
            names = read.Info?.Comic;
        }
        else
        {
            try
            {
                names = _imports.ReadComicInfo(run.Library, file.RelativePath);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                names = null;
            }
        }
        return names;
    }

    // Biggest overlaps first; each existing book anchors at most one found book.
    private static Dictionary<FoundBook, long> PickAnchors(ScanRun run, List<FoundBook> books)
    {
        List<(FoundBook Book, long BookId, int Count)> overlaps = new List<(FoundBook, long, int)>();
        foreach (FoundBook book in books)
        {
            Dictionary<long, int> counts = new Dictionary<long, int>();
            foreach (FoundEdition edition in book.Editions)
            {
                foreach (FoundFile file in edition.Files)
                {
                    ScannedFileData stored = run.Placements[file.RelativePath].Stored;
                    HashSet<long> bookIds = new HashSet<long>();
                    foreach (FileUseData use in stored?.Uses ?? new List<FileUseData>())
                    {
                        bookIds.Add(use.BookId);
                    }
                    foreach (long bookId in bookIds)
                    {
                        counts[bookId] = counts.GetValueOrDefault(bookId) + 1;
                    }
                }
            }
            foreach (KeyValuePair<long, int> count in counts)
            {
                overlaps.Add((book, count.Key, count.Value));
            }
        }
        overlaps.Sort((a, b) =>
        {
            int result = b.Count.CompareTo(a.Count);
            result = result != 0 ? result : string.CompareOrdinal(a.Book.Key, b.Book.Key);
            return result != 0 ? result : a.BookId.CompareTo(b.BookId);
        });

        Dictionary<FoundBook, long> anchors = new Dictionary<FoundBook, long>();
        HashSet<long> taken = new HashSet<long>();
        foreach ((FoundBook book, long bookId, int _) in overlaps)
        {
            if (!anchors.ContainsKey(book) && !taken.Contains(bookId))
            {
                anchors[book] = bookId;
                taken.Add(bookId);
            }
        }
        return anchors;
    }

    // A known file in the wrong place is removed and imported fresh (its old edition's
    // progress doesn't follow; a private edition stays private to the same user).
    private ImportedIds ImportInto(ScanRun run, FoundFile file, Placement placement, long? bookId, long? editionId, string editionName,
        ComicName comic)
    {
        ImportedIds ids = null;
        FileRead read = placement.Read;
        long? privateTo = null;
        if (placement.Stored != null)
        {
            privateTo = placement.Stored.Uses.Count > 0 ? placement.Stored.Uses[0].PrivateToUserId : null;
            _scans.RemoveStoredFile(placement.Stored.Id);
            // The book it leaves (deleted at the end of the scan if that was its last file).
            Updated(placement.Stored);
            read = Read(run.Library, file.RelativePath);
        }

        if (read.Status == ImportStatus.Imported)
        {
            ImportRequest request = new ImportRequest
            {
                Library = run.Library,
                RelativePath = file.RelativePath,
                ExistingEditionId = editionId,
                ExistingBookId = editionId == null ? bookId : null,
                EditionName = editionName,
                PrivateToUserId = privateTo,
                Comic = bookId == null && comic != null ? ComicPlacement(comic) : null,
            };
            try
            {
                ids = _imports.Import(request, read).Ids;
                if (bookId == null)
                {
                    _hints.BooksAdded(ids.BookId);
                }
                else
                {
                    _hints.BooksUpdated(ids.BookId);
                }
                if (placement.Stored != null)
                {
                    run.Summary.Regrouped++;
                    _log.Debug($"Regrouped: \"{file.RelativePath}\" (edition \"{editionName}\")");
                }
                else
                {
                    run.Summary.Added++;
                    _log.Debug($"Added: \"{file.RelativePath}\" (edition \"{editionName}\")");
                }
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                _log.Error($"Importing \"{file.RelativePath}\" in library \"{run.Library.Name}\" failed.", e);
            }
        }
        else if (read.Status != ImportStatus.Missing)
        {
            Problem(run, file, ProblemText(read));
        }
        return ids;
    }

    // The books using a stored file whose state changed (live-updates hint).
    private void Updated(ScannedFileData stored)
    {
        foreach (FileUseData use in stored.Uses)
        {
            _hints.BooksUpdated(use.BookId);
        }
    }

    private void Place(ScanRun run, FoundFile found, ScannedFileData stored, FileRead read)
    {
        _problems.Forget(run.Library.Id, found.RelativePath);
        run.Placements[found.RelativePath] = new Placement { Stored = stored, Read = read };
        run.Readable.Add(found);
    }

    private void Problem(ScanRun run, FoundFile found, string problem)
    {
        if (_problems.Report(run.Library, found.RelativePath, found.SizeBytes, found.ModifiedAt, problem))
        {
            run.Summary.Problems++;
        }
    }

    // A file that can't even be opened (permissions, a share hiccup) is treated as broken. A
    // readable file whose content is the wrong kind for the library (a CBZ renamed .epub in a
    // Books library) is unsupported there, like the extension rule.
    private FileRead Read(LibraryData library, string relativePath)
    {
        FileRead read;
        try
        {
            read = _imports.ReadFile(library, relativePath);
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
        {
            read = new FileRead { RelativePath = relativePath, Status = ImportStatus.Broken, Problem = $"It couldn't be read ({e.Message})." };
        }
        string mismatch = read.Status == ImportStatus.Imported ? FileClassifier.FormatMismatch(read.Info.Format, library.Type) : null;
        if (mismatch != null)
        {
            read.Status = ImportStatus.Unsupported;
            read.Problem = mismatch;
        }
        return read;
    }

    private static string ProblemText(FileRead read)
    {
        string title = read.Info?.Title;
        return string.IsNullOrWhiteSpace(title) ? read.Problem : $"{read.Problem} (\"{title}\")";
    }

    private long Now()
    {
        return _time.GetUtcNow().ToUnixTimeMilliseconds();
    }

    private void LogSummary(LibraryData library, ScanSummary s)
    {
        switch (s.Status)
        {
            case WalkStatus.RootMissing:
                _log.Warn($"Skipped scanning \"{library.Name}\": {library.RootPath} isn't there (share offline or not mounted?). Nothing was marked missing.");
                break;
            case WalkStatus.RootEmpty:
                _log.Warn($"Skipped scanning \"{library.Name}\": {library.RootPath} is empty (share not mounted?). Nothing was marked missing.");
                break;
            case WalkStatus.Failed:
                _log.Warn($"Skipped scanning \"{library.Name}\": a folder couldn't be listed. Nothing was marked missing.");
                break;
            case WalkStatus.Cancelled:
                _log.Info($"Stopped scanning \"{library.Name}\" for shutdown after {s.Added} added; the next scan picks up the rest.");
                break;
            default:
                _log.Info($"Scanned \"{library.Name}\" in {s.DurationMs / 1000.0:0.0} s: {s.Added} added, {s.Changed} changed, "
                    + $"{s.Moved} moved, {s.Regrouped} regrouped, {s.NowMissing} now missing, {s.Returned} back, "
                    + $"{s.RemovedMissing} missing over 7 days removed, {s.RemovedBooks} books removed, {s.Problems} new problems");
                break;
        }
    }

    private sealed class Placement
    {
        // A known stored file (unchanged, changed in place, or moved)...
        public ScannedFileData Stored { get; set; }
        // ...or a new file, already read and hashed.
        public FileRead Read { get; set; }
    }

    private sealed class ScanRun
    {
        // bookId -> edition name (ignoring case) -> editionId
        private readonly Dictionary<long, Dictionary<string, long>> _editions = new Dictionary<long, Dictionary<string, long>>();

        public ScanRun(LibraryData library, List<ScannedFileData> stored, ScanSummary summary, CancellationToken stopping)
        {
            Library = library;
            Stopping = stopping;
            Stored = stored;
            Summary = summary;
            foreach (ScannedFileData file in stored)
            {
                ByPath[file.RelativePath] = file;
                if (!BySha256.TryGetValue(file.Sha256, out List<ScannedFileData> same))
                {
                    same = new List<ScannedFileData>();
                    BySha256[file.Sha256] = same;
                }
                same.Add(file);
                foreach (FileUseData use in file.Uses)
                {
                    AddEdition(use.BookId, use.EditionName, use.EditionId);
                }
            }
        }

        public LibraryData Library { get; }
        public CancellationToken Stopping { get; }
        public List<ScannedFileData> Stored { get; }
        public ScanSummary Summary { get; }
        public Dictionary<string, ScannedFileData> ByPath { get; } = new Dictionary<string, ScannedFileData>(StringComparer.Ordinal);
        // Known files by content, for spotting moves without a pass over every file.
        public Dictionary<string, List<ScannedFileData>> BySha256 { get; } = new Dictionary<string, List<ScannedFileData>>(StringComparer.Ordinal);
        public HashSet<string> FoundPaths { get; } = new HashSet<string>(StringComparer.Ordinal);
        public HashSet<long> Seen { get; } = new HashSet<long>();
        public Dictionary<string, Placement> Placements { get; } = new Dictionary<string, Placement>(StringComparer.Ordinal);
        // Found book files that can be grouped: readable ones and known unchanged ones.
        public List<FoundFile> Readable { get; } = new List<FoundFile>();
        // Paths of known files that moved or changed in place this scan.
        public HashSet<string> Touched { get; } = new HashSet<string>(StringComparer.Ordinal);

        public long? FindEdition(long bookId, string name)
        {
            long? id = null;
            if (_editions.TryGetValue(bookId, out Dictionary<string, long> byName) && byName.TryGetValue(name, out long editionId))
            {
                id = editionId;
            }
            return id;
        }

        // The first edition with a name wins.
        public void AddEdition(long bookId, string name, long editionId)
        {
            if (!_editions.TryGetValue(bookId, out Dictionary<string, long> byName))
            {
                byName = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
                _editions[bookId] = byName;
            }
            byName.TryAdd(name, editionId);
        }
    }
}
