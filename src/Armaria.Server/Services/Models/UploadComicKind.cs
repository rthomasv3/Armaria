namespace Armaria.Server.Services.Models;

// What an uploaded comic file is, as its number says in the file's name: a volume (v03), a
// chapter (ch012), an issue (#005), or nothing numbered (a one-shot or a Special).
public enum UploadComicKind
{
    Volume,
    Chapter,
    Issue,
    None,
}
