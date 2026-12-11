using System;
using System.IO;
using Armaria.Server.DataAccess.Abstractions;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Storage;
using Armaria.Server.Storage.Abstractions;

namespace Armaria.Server.Services;

// Whether a library's folder is really there. A share that isn't mounted leaves its mount
// point behind: a folder that exists and is empty. The scan and uploads both go by this.
public static class LibraryFolder
{
    // Nothing in it, or only Armaria's own uploads folder, which is never part of the
    // library. Throws as listing a folder does.
    public static bool IsEmpty(IFileSystem files, string root)
    {
        bool empty = files.ListFiles(root).Count == 0;
        if (empty)
        {
            foreach (FileDetails folder in files.ListDirectories(root))
            {
                empty = empty && folder.Name == UploadService.FolderName;
            }
        }
        return empty;
    }

    // Before anything is written into a library: its folder has to be there, and not empty
    // while Armaria knows files in it, which is what a share that's away looks like. Writing
    // then would put the file on the mount point, and make the next scan take the folder as
    // it is and mark every book missing. A new library's empty folder has no files on record.
    public static void RequireThere(IFileSystem files, ILibraryRepository libraries, LibraryData library)
    {
        if (!files.DirectoryExists(library.RootPath))
        {
            throw new DirectoryNotFoundException($"The folder {library.RootPath} isn't there");
        }
        bool empty;
        try
        {
            empty = IsEmpty(files, library.RootPath);
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
        {
            // Not known to be empty: the write itself says what's wrong with the folder.
            empty = false;
        }
        if (empty && libraries.HasFiles(library.Id))
        {
            throw new EmptyLibraryFolderException($"The folder {library.RootPath} is empty, but the library has files on record");
        }
    }
}
