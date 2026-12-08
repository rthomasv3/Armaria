using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Services.Abstractions;

// KOReader's progress sync for one signed-in e-reader.
// Positions go through the app's progress writes: the same status rules and progress hints.
public interface IKoSyncService
{
    // Saves a push and returns the server's time (Unix seconds). A document the user has no
    // file for, a string that doesn't fit the file, or the string this e-reader last pushed
    // or was sent for that edition changes nothing; KOReader is told it worked either way,
    // since it retries anything else for weeks.
    long Push(UserData user, DeviceData device, KoSyncPush push);

    // The user's place in the edition this document belongs to, as KOReader reads it; null
    // when there's nothing to send. What's sent becomes the e-reader's last string. A place
    // this e-reader pushed carries the KOReader model and id it was pushed with (so KOReader
    // knows it's its own); any other, the reading device's name.
    KoSyncPosition Pull(UserData user, DeviceData device, string document);

    // A book status from Armaria's KOReader plugin, in KOReader's words, stamped on arrival
    // like a push: "complete" (Finished) finishes the book; "reading" un-finishes a finished
    // one (in progress at its place, or unread without one); "new" (Reset) makes it unread
    // and forgets the e-reader's last string for that edition. Anything else ("abandoned"
    // for On hold) changes nothing for now. The plugin sends every change, so what they
    // mean stays the server's choice. Returns
    // the server's time (Unix seconds); an unknown document changes nothing, as for pushes.
    long SetStatus(UserData user, DeviceData device, string document, string status);
}
