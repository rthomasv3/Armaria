using System.Collections.Generic;
using System.IO;
using Armaria.Server.Storage;

namespace Armaria.Server.Storage.Abstractions;

// Disk access for services, behind an interface so their unit tests never touch disk
// (the files-on-disk counterpart of a repository). Grows with the scanner.
public interface IFileSystem
{
    bool DirectoryExists(string path);

    // A seekable, read-only stream.
    Stream OpenRead(string path);

    // Size and last-modified time (Unix milliseconds UTC), or null when there's no file.
    FileDetails GetFile(string path);

    bool FileExists(string path);

    // Creates the parent folders as needed.
    void WriteAllBytes(string path, byte[] data);

    // The files directly inside a folder (name, size, modified time); empty when the
    // folder doesn't exist.
    List<FileDetails> ListFiles(string directory);

    // The folders directly inside a folder (name and modified time; size 0); empty when
    // it doesn't exist. Symbolic links to folders are left out, so a link loop can't trap
    // a walk.
    List<FileDetails> ListDirectories(string directory);

    // The type of filesystem a folder is on, as the mount table names it ("ext4", "cifs",
    // "nfs4", "fuse.sshfs"...); null when it can't be told.
    string GetFileSystemType(string path);

    // Watches a folder and everything below it. changed runs on any create, change, delete
    // or rename; failed when the watcher itself breaks (e.g. its event buffer overflowed).
    // Throws when the folder can't be watched. Dispose to stop.
    System.IDisposable Watch(string directory, System.Action changed, System.Action<System.Exception> failed);

    // No error when the file is already gone.
    void DeleteFile(string path);

    // A write-only stream at the end of the file, created along with its parent folders
    // as needed. Others may read the file while it's open.
    Stream OpenAppend(string path);
}
