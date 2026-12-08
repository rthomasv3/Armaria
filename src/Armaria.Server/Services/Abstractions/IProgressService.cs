using System.Collections.Generic;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Services.Abstractions;

// Reading progress for the app API. Every change sends the user a progress hint.
public interface IProgressService
{
    // The user's status and positions for a book, as the app reads them: a KOReader place
    // in an EPUB comes as the web reader's CFI (or, when it can't be converted, its chapter
    // and progression with no anchor), a MOBI's with no anchor. Null when they can't see
    // the book.
    BookProgressData GetProgress(long bookId, UserData user);

    // A reading action's position in one edition, from this device, stamped now (or, queued
    // offline, at its corrected device time: edit.Time).
    ProgressResult SavePosition(long bookId, long editionId, UserData user, DeviceData device, PositionEdit edit);

    // A KOReader sync push, stamped now: KOReader's string kept as it is (kind
    // koreader_xpointer; none for a page) at the place given. Only the KOReader layer calls
    // it, so only the place's range is checked.
    ProgressResult SaveKoReaderPosition(long bookId, long editionId, long fileId, UserData user, DeviceData device, KoReaderWrite write);

    // Mark as finished, or Mark as unread (which clears the positions in every edition).
    // time: queued offline, when it happened by the device's clock; null for now.
    ProgressResult SetStatus(long bookId, UserData user, ReadingStatus status, DeviceTime time = null);

    // A finished book back to in progress at its place, or unread when it has none
    // (IProgressRepository.Unfinish). Stale when it isn't finished. time as for SetStatus.
    ProgressResult Unfinish(long bookId, UserData user, DeviceTime time = null);

    // Back to the start of an edition (default: the most recently read one) as the newest
    // reading, and in progress again. time as for SetStatus.
    ProgressResult StartOver(long bookId, UserData user, DeviceData device, long? editionId, DeviceTime time = null);

    // The section list foliate-js reports the first time a MOBI or AZW3 file is opened.
    ProgressStatus SaveResources(long bookId, long fileId, UserData user, IReadOnlyList<long> sizes);
}
