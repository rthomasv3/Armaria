using System;
using Armaria.Server.DataAccess.Abstractions;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Scanning;
using Armaria.Server.Services.Abstractions;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Services;

public sealed class KoSyncService : IKoSyncService
{
    private readonly IKoSyncRepository _koSync;
    private readonly IProgressService _progress;
    private readonly IProgressRepository _positions;
    private readonly IKoReaderConverter _converter;
    private readonly TimeProvider _time;

    public KoSyncService(IKoSyncRepository koSync, IProgressService progress, IProgressRepository positions, IKoReaderConverter converter,
        TimeProvider time)
    {
        _koSync = koSync;
        _progress = progress;
        _positions = positions;
        _converter = converter;
        _time = time;
    }

    public long Push(UserData user, DeviceData device, KoSyncPush push)
    {
        long now = _time.GetUtcNow().ToUnixTimeMilliseconds();
        KoSyncFileData file = Find(push.Document, user);
        // KOReader pushes on every sleep and close, read or not: the same string again is
        // no reading.
        if (file != null && KoReaderPositions.TryParse(file.Format, file.ResourceCount, push.Progress, out int index, out string anchor)
            && _koSync.GetLastPush(device.Id, file.EditionId)?.Progress != push.Progress)
        {
            ProgressResult saved = _progress.SaveKoReaderPosition(file.BookId, file.EditionId, file.FileId, user, device,
                Place(file, index, anchor, push.Percentage));
            if (saved.Status == ProgressStatus.Success)
            {
                _koSync.SetPushed(device.Id, file.EditionId, push.Progress, now, push.Device, push.DeviceId);
                // KOReader can't page past the end, so a PDF's or comic's last page is the
                // end (as for page streaming). EPUB books wait for Kobo testing.
                bool paged = file.Format == FileFormat.Pdf || FileClassifier.ReadsAsPages(file.Format, file.LibraryType);
                if (paged && file.ResourceCount > 0 && index == file.ResourceCount - 1)
                {
                    _progress.SetStatus(file.BookId, user, ReadingStatus.Finished);
                }
            }
        }
        return now / 1000;
    }

    public KoSyncPosition Pull(UserData user, DeviceData device, string document)
    {
        KoSyncPosition position = null;
        KoSyncFileData file = Find(document, user);
        // As stored (KOReader's own strings unchanged); FindFile has checked the user can see it.
        PositionData place = file == null ? null : _positions.Get(file.BookId, user.Id).Positions.Find(p => p.EditionId == file.EditionId);
        string text = place == null ? null : Format(file, place);
        if (text != null)
        {
            // If KOReader takes it, it pushes the same string back on its next close or sleep:
            // that's an echo, not reading.
            KoSyncLastPushData last = place.DeviceId == device.Id ? _koSync.GetLastPush(device.Id, file.EditionId) : null;
            _koSync.SetSent(device.Id, file.EditionId, text, _time.GetUtcNow().ToUnixTimeMilliseconds());
            position = new KoSyncPosition
            {
                Progress = text,
                Percentage = place.TotalProgression ?? 0,
                Device = place.DeviceName ?? "Armaria",
                DeviceId = place.DeviceId == null ? "armaria" : $"armaria-{place.DeviceId}",
                Timestamp = place.ReadAt / 1000,
            };
            // Its own place goes back with the model and id it was pushed with, so KOReader
            // recognises it and leaves it alone, as with the reference server. Everyone else
            // sees the name the user gave the device that read it.
            if (last?.Progress == text && last.KoReaderDevice != null && last.KoReaderDeviceId != null)
            {
                position.Device = last.KoReaderDevice;
                position.DeviceId = last.KoReaderDeviceId;
            }
        }
        return position;
    }

    public long SetStatus(UserData user, DeviceData device, string document, string status)
    {
        long now = _time.GetUtcNow().ToUnixTimeMilliseconds();
        KoSyncFileData file = Find(document, user);
        if (file != null && status == "complete")
        {
            _progress.SetStatus(file.BookId, user, ReadingStatus.Finished);
        }
        else if (file != null && status == "reading")
        {
            // Only un-finishes: "reading" on a book that isn't finished changes nothing.
            _progress.Unfinish(file.BookId, user);
        }
        else if (file != null && status == "new")
        {
            ProgressResult cleared = _progress.SetStatus(file.BookId, user, ReadingStatus.Unread);
            if (cleared.Status == ProgressStatus.Success)
            {
                _koSync.ClearLastPush(device.Id, file.EditionId);
            }
        }
        return now / 1000;
    }

    // Where a push is in our terms: an EPUB's chapter and how far through it (the converter
    // reads the chapter; its start when it can't); a MOBI's KOReader share of the whole file;
    // a page as it is. A comic EPUB's chapter is its page (KOReader opens it as an EPUB, one
    // chapter for each page), so that's a page as it is too.
    private KoReaderWrite Place(KoSyncFileData file, int index, string anchor, double percentage)
    {
        KoReaderWrite write = new KoReaderWrite { ResourceIndex = index, Anchor = anchor };
        if (file.Format == FileFormat.Epub && !FileClassifier.ReadsAsPages(file.Format, file.LibraryType))
        {
            write.Progression = _converter.FromKoReader(file.FileId, anchor)?.Progression ?? 0;
        }
        else if (file.Format == FileFormat.Mobi)
        {
            write.FileShare = percentage;
        }
        return write;
    }

    // A web reader place in an EPUB goes to KOReader as the exact character (else its
    // element, else the chapter start); the rest as KoReaderPositions has them.
    private string Format(KoSyncFileData file, PositionData place)
    {
        bool webEpub = file.Format == FileFormat.Epub && place.FileId == file.FileId && place.AnchorKind == AnchorKind.Cfi;
        return webEpub
            ? _converter.ToKoReader(file.FileId, place.ResourceIndex, place.Anchor) ?? KoReaderPositions.Format(file, place)
            : KoReaderPositions.Format(file, place);
    }

    private KoSyncFileData Find(string document, UserData user)
    {
        return string.IsNullOrEmpty(document) ? null : _koSync.FindFile(document.ToLowerInvariant(), user.Id);
    }
}
