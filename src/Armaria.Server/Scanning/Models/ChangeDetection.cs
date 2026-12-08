namespace Armaria.Server.Scanning.Models;

public enum ChangeDetection
{
    // Not watched (none set up yet).
    None,
    // A file watcher (inotify) on the whole folder tree, scanning 60 s after the last change.
    Watcher,
    // Network and FUSE shares, where a watcher misses changes made from other computers:
    // the root folder is listed every 60 s, and a scan starts once a change has settled.
    Listing,
}
