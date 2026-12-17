using Armaria.Server.DataAccess.Data;

namespace Armaria.Server.DataAccess.Abstractions;

// KOReader sync's own storage: which file a document id is, and the last progress string
// each e-reader pushed or was sent per edition (koreader_last_push).
public interface IKoSyncRepository
{
    // The present file with this partial MD5; when several editions have it, the one in
    // the edition the user read most recently. Null when there's none.
    KoSyncFileData FindFile(string koreaderMd5, long userId);

    // Null when the device has never pushed or been sent one for this edition.
    KoSyncLastPushData GetLastPush(long deviceId, long editionId);

    // A push: the string and the KOReader model and id it came with.
    void SetPushed(long deviceId, long editionId, string progress, long at, string koreaderDevice, string koreaderDeviceId);

    // A pull: the string sent, keeping the model and id of the last push.
    void SetSent(long deviceId, long editionId, string progress, long at);

    // Forgets the device's last string for the edition (KOReader's Reset), so a push of that
    // same place after re-reading counts as reading.
    void ClearLastPush(long deviceId, long editionId);

    // An EPUB book that's on disk, with its chapters; null for another format, a missing file,
    // or an EPUB in a Comics library (its resource index is page images, not chapters).
    EpubFileData GetEpub(long fileId);
}
