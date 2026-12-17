using System;
using System.Collections.Generic;
using Armaria.Server.DataAccess.Abstractions;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Live;
using Armaria.Server.Scanning;
using Armaria.Server.Services.Abstractions;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Services;

// Checks positions and status changes from the app, stamps them with the server's clock
// and the session's device, and computes the total progression with one formula for every
// client. The status rules live in the repository's
// transactions; see IProgressRepository.
public sealed class ProgressService : IProgressService
{
    // Long enough for any real CFI; a guard against junk, not a format check.
    public const int MaxAnchor = 4096;
    public const int MaxSections = 100_000;

    private readonly IProgressRepository _progress;
    private readonly IBookRepository _books;
    private readonly TimeProvider _time;
    private readonly ILiveHints _hints;
    private readonly IKoReaderConverter _koReader;

    public ProgressService(IProgressRepository progress, IBookRepository books, TimeProvider time, ILiveHints hints, IKoReaderConverter koReader)
    {
        _progress = progress;
        _books = books;
        _koReader = koReader;
        _time = time;
        _hints = hints;
    }

    public BookProgressData GetProgress(long bookId, UserData user)
    {
        return CanSee(bookId, user) ? ForApp(_progress.Get(bookId, user.Id)) : null;
    }

    public ProgressResult SavePosition(long bookId, long editionId, UserData user, DeviceData device, PositionEdit edit)
    {
        ProgressStatus status = ProgressStatus.NotFound;
        long? readAt = ReadAt(edit.Time);
        if (readAt == null)
        {
            status = ProgressStatus.InvalidTime;
        }
        else if (CanSee(bookId, user))
        {
            ProgressFileData file = _progress.GetFile(bookId, edit.FileId, user.Id);
            if (file == null || file.EditionId != editionId)
            {
                status = _progress.GetStartFile(bookId, editionId, user.Id) == null ? ProgressStatus.NotFound : ProgressStatus.InvalidFile;
            }
            else
            {
                status = Validate(file, edit);
                if (status == ProgressStatus.Success)
                {
                    PositionData position = new PositionData
                    {
                        EditionId = editionId,
                        FileId = file.FileId,
                        ResourceIndex = edit.ResourceIndex,
                        Progression = edit.Progression,
                        TotalProgression = TotalProgression(file, edit.ResourceIndex, edit.Progression),
                        AnchorKind = edit.AnchorKind.Value,
                        Anchor = edit.AnchorKind == AnchorKind.None ? null : edit.Anchor,
                        ReadAt = readAt.Value,
                        DeviceId = device?.Id,
                    };
                    status = Status(_progress.SavePosition(user.Id, bookId, position));
                    if (status == ProgressStatus.Success)
                    {
                        SaveReadingTime(file, user, edit);
                    }
                }
            }
        }
        return Changed(bookId, user, status, device);
    }

    public ProgressResult SaveKoReaderPosition(long bookId, long editionId, long fileId, UserData user, DeviceData device, KoReaderWrite write)
    {
        ProgressStatus status = ProgressStatus.NotFound;
        ProgressFileData file = CanSee(bookId, user) ? _progress.GetFile(bookId, fileId, user.Id) : null;
        if (file != null && file.EditionId == editionId)
        {
            (int index, double progression) = write.FileShare != null
                ? Spread(file, write.FileShare.Value)
                : (write.ResourceIndex, write.Progression);
            status = ValidatePlace(file, index, progression, AnchorKind.None, null);
            if (status == ProgressStatus.Success && write.Anchor != null && write.Anchor.Length > MaxAnchor)
            {
                status = ProgressStatus.InvalidAnchor;
            }
            if (status == ProgressStatus.Success)
            {
                status = Status(_progress.SavePosition(user.Id, bookId, new PositionData
                {
                    EditionId = editionId,
                    FileId = fileId,
                    ResourceIndex = index,
                    Progression = progression,
                    TotalProgression = TotalProgression(file, index, progression),
                    AnchorKind = write.Anchor == null ? AnchorKind.None : AnchorKind.KoReaderXPointer,
                    Anchor = write.Anchor,
                    ReadAt = Now(),
                    DeviceId = device.Id,
                }));
            }
        }
        return Changed(bookId, user, status, device);
    }

    // A share of the whole file laid over its sections by size: the section it falls in and
    // how far through that section. The start before the file has sections.
    public static (int Index, double Progression) Spread(ProgressFileData file, double share)
    {
        long all = 0;
        foreach (long size in file.ResourceSizes)
        {
            all += size;
        }
        if (all <= 0 || !double.IsFinite(share))
        {
            return (0, 0);
        }
        double target = Math.Clamp(share, 0, 1) * all;
        long before = 0;
        for (int i = 0; i < file.ResourceSizes.Count; i++)
        {
            long size = file.ResourceSizes[i];
            if (target < before + size || i == file.ResourceSizes.Count - 1)
            {
                return (i, size == 0 ? 0 : Math.Clamp((target - before) / size, 0, 1));
            }
            before += size;
        }
        return (0, 0);
    }

    public ProgressResult SetStatus(long bookId, UserData user, ReadingStatus status, DeviceTime time = null)
    {
        ProgressStatus result = ProgressStatus.NotFound;
        long? at = ReadAt(time);
        if (status == ReadingStatus.InProgress)
        {
            result = ProgressStatus.InvalidStatus;
        }
        else if (at == null)
        {
            result = ProgressStatus.InvalidTime;
        }
        else if (CanSee(bookId, user))
        {
            result = Status(_progress.SetStatus(user.Id, bookId, status, at.Value));
        }
        return Changed(bookId, user, result);
    }

    public ProgressResult Unfinish(long bookId, UserData user, DeviceTime time = null)
    {
        ProgressStatus result = ProgressStatus.NotFound;
        long? at = ReadAt(time);
        if (at == null)
        {
            result = ProgressStatus.InvalidTime;
        }
        else if (CanSee(bookId, user))
        {
            result = Status(_progress.Unfinish(user.Id, bookId, at.Value));
        }
        return Changed(bookId, user, result);
    }

    public ProgressResult StartOver(long bookId, UserData user, DeviceData device, long? editionId, DeviceTime time = null)
    {
        ProgressStatus status = ProgressStatus.NotFound;
        long? at = ReadAt(time);
        if (at == null)
        {
            status = ProgressStatus.InvalidTime;
        }
        else if (CanSee(bookId, user))
        {
            // The edition asked for, else the one read most recently, else the first one.
            List<PositionData> positions = _progress.Get(bookId, user.Id).Positions;
            long? edition = editionId ?? (positions.Count > 0 ? positions[0].EditionId : null);
            PositionData current = positions.Find(p => p.EditionId == edition);
            ProgressFileData file = current != null
                ? _progress.GetFile(bookId, current.FileId, user.Id)
                : _progress.GetStartFile(bookId, edition, user.Id);
            if (file != null)
            {
                PositionData start = new PositionData
                {
                    EditionId = file.EditionId,
                    FileId = file.FileId,
                    ResourceIndex = 0,
                    Progression = 0,
                    TotalProgression = TotalProgression(file, 0, 0),
                    AnchorKind = AnchorKind.None,
                    ReadAt = at.Value,
                    DeviceId = device?.Id,
                };
                status = Status(_progress.StartOver(user.Id, bookId, start));
            }
        }
        return Changed(bookId, user, status);
    }

    public ProgressStatus SaveResources(long bookId, long fileId, UserData user, IReadOnlyList<long> sizes)
    {
        ProgressStatus status = ProgressStatus.NotFound;
        ProgressFileData file = CanSee(bookId, user) ? _progress.GetFile(bookId, fileId, user.Id) : null;
        if (file != null)
        {
            if (file.Format != FileFormat.Mobi && file.Format != FileFormat.Azw3)
            {
                status = ProgressStatus.NotSectioned;
            }
            else if (!ValidSizes(sizes))
            {
                status = ProgressStatus.InvalidSizes;
            }
            else
            {
                status = _progress.SaveResources(file.StoredFileId, sizes) == ResourceListWrite.Different
                    ? ProgressStatus.ResourcesDiffer
                    : ProgressStatus.Success;
            }
        }
        return status;
    }

    // Whole-file progress from the resource index: for books, the share of the text (by
    // uncompressed size) before the position; for pages, the pages up to and including this
    // one, so the last page is 100% (as KOReader counts). Null without a resource index.
    public static double? TotalProgression(ProgressFileData file, int resourceIndex, double progression)
    {
        double? total = null;
        List<long> sizes = file.ResourceSizes;
        if (sizes.Count > 0 && resourceIndex >= 0 && resourceIndex < sizes.Count)
        {
            if (IsPaged(file))
            {
                total = (resourceIndex + 1) / (double)sizes.Count;
            }
            else
            {
                long all = 0;
                long before = 0;
                for (int i = 0; i < sizes.Count; i++)
                {
                    all += sizes[i];
                    before += i < resourceIndex ? sizes[i] : 0;
                }
                if (all > 0)
                {
                    total = Math.Clamp((before + sizes[resourceIndex] * progression) / all, 0, 1);
                }
            }
        }
        return total;
    }

    // What the web reader sent with the position: the file's text length and the speed.
    private void SaveReadingTime(ProgressFileData file, UserData user, PositionEdit edit)
    {
        if (edit.TextLength != null)
        {
            _progress.SaveTextLength(file.StoredFileId, edit.TextLength.Value);
        }
        if (edit.CharsPerMinute != null)
        {
            _progress.SaveReadingSpeed(user.Id, new ReadingSpeedData
            {
                CharsPerMinute = edit.CharsPerMinute.Value,
                Minutes = edit.SpeedMinutes.Value,
                UpdatedAt = Now(),
            });
        }
    }

    // A place in a file as the app sends it (positions and bookmarks): InvalidPosition for a
    // progression outside 0-1 (or not 0 on a page) or a resource index past the file's end;
    // InvalidAnchor for an unknown kind, KOReader's (only its layer writes those), or an anchor
    // that doesn't fit its kind.
    public static ProgressStatus ValidatePlace(ProgressFileData file, int resourceIndex, double progression, AnchorKind? kind, string anchor)
    {
        ProgressStatus status = ProgressStatus.Success;
        bool paged = IsPaged(file);
        if (!double.IsFinite(progression) || progression < 0 || progression > 1 || (paged && progression != 0)
            || resourceIndex < 0 || (file.ResourceSizes.Count > 0 && resourceIndex >= file.ResourceSizes.Count))
        {
            status = ProgressStatus.InvalidPosition;
        }
        else if (kind == null || kind == AnchorKind.KoReaderXPointer
            || (kind == AnchorKind.None && !string.IsNullOrEmpty(anchor))
            || (kind == AnchorKind.Cfi && (paged || !IsCfi(anchor))))
        {
            status = ProgressStatus.InvalidAnchor;
        }
        return status;
    }

    private static ProgressStatus Validate(ProgressFileData file, PositionEdit edit)
    {
        ProgressStatus status = ValidatePlace(file, edit.ResourceIndex, edit.Progression, edit.AnchorKind, edit.Anchor);
        if (status == ProgressStatus.Success)
        {
            if (edit.TextLength != null
                && (FileClassifier.ReadsAsPages(file.Format, file.LibraryType) || !ReadingTime.ValidTextLength(edit.TextLength.Value)))
            {
                status = ProgressStatus.InvalidTextLength;
            }
            else if ((edit.CharsPerMinute == null) != (edit.SpeedMinutes == null)
                || (edit.CharsPerMinute != null && !ReadingTime.ValidSpeed(edit.CharsPerMinute.Value, edit.SpeedMinutes.Value)))
            {
                status = ProgressStatus.InvalidSpeed;
            }
        }
        return status;
    }

    private static bool IsCfi(string anchor)
    {
        return anchor != null && anchor.Length <= MaxAnchor
            && anchor.StartsWith("epubcfi(", StringComparison.Ordinal) && anchor.EndsWith(')');
    }

    private static bool ValidSizes(IReadOnlyList<long> sizes)
    {
        bool valid = sizes != null && sizes.Count > 0 && sizes.Count <= MaxSections;
        for (int i = 0; valid && i < sizes.Count; i++)
        {
            valid = sizes[i] >= 0;
        }
        return valid;
    }

    // A place in it is a page: a PDF, a CBZ, or an EPUB in a Comics library.
    private static bool IsPaged(ProgressFileData file)
    {
        return file.Format == FileFormat.Pdf || FileClassifier.ReadsAsPages(file.Format, file.LibraryType);
    }

    private static ProgressStatus Status(ProgressWrite write)
    {
        return write == ProgressWrite.Saved ? ProgressStatus.Success : ProgressStatus.Stale;
    }

    // On success: tells the user's other pages and devices, and reads back the book's state.
    // savedBy: the device a place save came from (the hint names it); not given for a change
    // of status, which every open reader asks the server about.
    private ProgressResult Changed(long bookId, UserData user, ProgressStatus status, DeviceData savedBy = null)
    {
        ProgressResult result = new ProgressResult { Status = status };
        if (status == ProgressStatus.Success)
        {
            _hints.ProgressChanged(user.Id, bookId, savedBy?.Id);
            result.Progress = ForApp(_progress.Get(bookId, user.Id));
        }
        return result;
    }

    // KOReader's places as the web reader reads them: an EPUB's as a CFI when it converts,
    // else (and a MOBI's always) the chapter and progression stored with it.
    private BookProgressData ForApp(BookProgressData progress)
    {
        foreach (PositionData position in progress.Positions)
        {
            if (position.AnchorKind == AnchorKind.KoReaderXPointer)
            {
                string cfi = _koReader.FromKoReader(position.FileId, position.Anchor)?.Cfi;
                position.AnchorKind = cfi == null ? AnchorKind.None : AnchorKind.Cfi;
                position.Anchor = cfi;
            }
        }
        return progress;
    }

    private bool CanSee(long bookId, UserData user)
    {
        return _books.GetVisibleIds(new[] { bookId }, user.Id).Contains(bookId);
    }

    // When a change happened: now for an online write; for one
    // queued offline, its device time moved by the gap between the device's clock and the
    // server's as it was sent, and never later than now. Null for a device time that doesn't
    // add up (one of the two missing, negative or past the year 9999, or At after SentAt).
    public static long? CorrectedTime(DeviceTime time, long now)
    {
        long? result = now;
        if (time != null && (time.At != null || time.SentAt != null))
        {
            const long latest = 253402300799999;
            bool valid = time.At != null && time.SentAt != null && time.At.Value >= 0
                && time.At.Value <= time.SentAt.Value && time.SentAt.Value <= latest;
            result = valid ? Math.Min(now, time.At.Value + (now - time.SentAt.Value)) : null;
        }
        return result;
    }

    private long? ReadAt(DeviceTime time)
    {
        return CorrectedTime(time, Now());
    }

    private long Now()
    {
        return _time.GetUtcNow().ToUnixTimeMilliseconds();
    }
}
