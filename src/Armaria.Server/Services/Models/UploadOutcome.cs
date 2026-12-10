namespace Armaria.Server.Services.Models;

public enum UploadOutcome
{
    // Ready: Add puts the file in the library.
    Add,
    // Something is still needed from the uploader (a title, a number, an edition name).
    Ask,
    // Nothing to add: the library already has this file, or it can't be read.
    Stop,
}
