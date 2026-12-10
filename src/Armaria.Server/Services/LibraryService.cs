using System;
using System.Collections.Generic;
using System.IO;
using Armaria.Server.DataAccess.Abstractions;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Live;
using Armaria.Server.Scanning;
using Armaria.Server.Services.Abstractions;
using Armaria.Server.Services.Models;
using Armaria.Server.Storage;
using Armaria.Server.Storage.Abstractions;

namespace Armaria.Server.Services;

// Library rules:
// - names are unique ignoring case;
// - the root is an absolute path to an existing folder, stored without a trailing slash;
// - roots never overlap each other (the scanner would import files twice) or the data
//   folder (a library around it would scan the database; one inside it would put books
//   on local-only storage);
// - the type is fixed once created (it changes how every folder is read).
public sealed class LibraryService : ILibraryService
{
    public const int MaxNameLength = 100;
    // Where the folder browser starts: the library volume in compose.yaml.
    public const string DefaultBrowseFolder = "/library";

    private readonly ILibraryRepository _libraries;
    private readonly IFileSystem _fileSystem;
    private readonly ServerConfig _config;
    private readonly IChangeMonitor _changes;
    private readonly ILiveHints _hints;

    public LibraryService(ILibraryRepository libraries, IFileSystem fileSystem, ServerConfig config, IChangeMonitor changes,
        ILiveHints hints)
    {
        _hints = hints;
        _libraries = libraries;
        _fileSystem = fileSystem;
        _config = config;
        _changes = changes;
    }

    public List<LibraryData> ListLibraries(UserData user)
    {
        return _libraries.GetVisible(user.Id);
    }

    public LibraryData GetLibrary(long id)
    {
        return _libraries.Get(id);
    }

    public LibraryResult CreateLibrary(string name, string rootPath, LibraryType type)
    {
        LibraryData library = new LibraryData { Name = name?.Trim(), RootPath = NormalizeRoot(rootPath), Type = type };
        LibraryStatus status = Validate(library, _libraries.GetAll());
        if (status == LibraryStatus.Success)
        {
            _libraries.Add(library);
            _hints.LibrariesChanged();
            _changes.LibraryChanged(library.Id);
        }
        return new LibraryResult { Status = status, Library = status == LibraryStatus.Success ? library : null };
    }

    public LibraryResult UpdateLibrary(long id, string name, string rootPath)
    {
        LibraryResult result;
        List<LibraryData> all = _libraries.GetAll();
        LibraryData existing = all.Find(l => l.Id == id);
        if (existing == null)
        {
            result = new LibraryResult { Status = LibraryStatus.NotFound };
        }
        else
        {
            LibraryData updated = new LibraryData
            {
                Id = existing.Id,
                Name = name?.Trim(),
                RootPath = NormalizeRoot(rootPath),
                Type = existing.Type,
                CreatedAt = existing.CreatedAt,
            };
            string oldRoot = existing.RootPath;
            LibraryStatus status = Validate(updated, all);
            if (status == LibraryStatus.Success)
            {
                _libraries.Update(updated);
                _hints.LibrariesChanged();
                // A new root is watched afresh and scanned; a rename needs neither.
                if (updated.RootPath != oldRoot)
                {
                    _changes.LibraryChanged(updated.Id);
                }
            }
            result = new LibraryResult { Status = status, Library = status == LibraryStatus.Success ? updated : null };
        }
        return result;
    }

    public bool DeleteLibrary(long id)
    {
        bool deleted = _libraries.Delete(id);
        if (deleted)
        {
            _hints.LibrariesChanged();
            _changes.LibraryRemoved(id);
        }
        return deleted;
    }

    public FolderListing ListFolders(string path)
    {
        string start = string.IsNullOrWhiteSpace(path)
            ? (_fileSystem.DirectoryExists(DefaultBrowseFolder) ? DefaultBrowseFolder : Path.GetPathRoot(Path.GetFullPath(DefaultBrowseFolder)))
            : path;
        FolderListing listing = new FolderListing { Path = NormalizeRoot(start) };
        if (listing.Path == null)
        {
            listing.Status = FolderListStatus.InvalidPath;
        }
        else if (!_fileSystem.DirectoryExists(listing.Path))
        {
            listing.Status = FolderListStatus.NotFound;
        }
        else
        {
            try
            {
                foreach (FileDetails folder in _fileSystem.ListDirectories(listing.Path))
                {
                    if (!folder.Name.StartsWith('.'))
                    {
                        listing.Folders.Add(folder.Name);
                    }
                }
                listing.Folders.Sort(StringComparer.OrdinalIgnoreCase);
                listing.Parent = Path.GetDirectoryName(listing.Path);
                listing.Status = FolderListStatus.Success;
            }
            catch (Exception e) when (e is UnauthorizedAccessException or IOException)
            {
                listing.Folders.Clear();
                listing.Status = FolderListStatus.Unreadable;
            }
        }
        return listing;
    }

    // Checks a new or edited library against the others (an edited one skips itself).
    private LibraryStatus Validate(LibraryData library, List<LibraryData> all)
    {
        LibraryStatus status = LibraryStatus.Success;
        if (string.IsNullOrEmpty(library.Name) || library.Name.Length > MaxNameLength)
        {
            status = LibraryStatus.InvalidName;
        }
        else if (all.Exists(l => l.Id != library.Id && string.Equals(l.Name, library.Name, StringComparison.OrdinalIgnoreCase)))
        {
            status = LibraryStatus.NameTaken;
        }
        else if (library.RootPath == null)
        {
            status = LibraryStatus.InvalidRootPath;
        }
        else if (!_fileSystem.DirectoryExists(library.RootPath))
        {
            status = LibraryStatus.RootNotFound;
        }
        else if (Overlaps(library.RootPath, NormalizeRoot(_config.DataDirectory))
            || all.Exists(l => l.Id != library.Id && Overlaps(library.RootPath, l.RootPath)))
        {
            status = LibraryStatus.RootOverlaps;
        }
        return status;
    }

    // An absolute path, resolved ("/library/./Books/" -> "/library/Books"), or null.
    public static string NormalizeRoot(string path)
    {
        string normalized = null;
        string trimmed = path?.Trim();
        if (!string.IsNullOrEmpty(trimmed) && Path.IsPathFullyQualified(trimmed))
        {
            normalized = Path.TrimEndingDirectorySeparator(Path.GetFullPath(trimmed));
        }
        return normalized;
    }

    // Same folder, or one inside the other. Ordinal: Linux paths are case-sensitive.
    public static bool Overlaps(string a, string b)
    {
        return a == b || IsInside(a, b) || IsInside(b, a);
    }

    private static bool IsInside(string path, string folder)
    {
        string prefix = folder.EndsWith(Path.DirectorySeparatorChar) ? folder : folder + Path.DirectorySeparatorChar;
        return path.StartsWith(prefix, StringComparison.Ordinal);
    }
}
