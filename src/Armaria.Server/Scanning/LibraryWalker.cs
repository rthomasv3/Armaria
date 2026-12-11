using System;
using System.Collections.Generic;
using System.IO;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Scanning.Models;
using Armaria.Server.Services;
using Armaria.Server.Storage;
using Armaria.Server.Storage.Abstractions;

namespace Armaria.Server.Scanning;

// Lists every book and unsupported file under a library root. Reads names, sizes and
// modified times only; nothing is opened. In a Comics library a file in a folder shape the
// convention doesn't allow (too deep, Series/Vol 01/Extras/) is listed as unsupported, so it's
// logged and never imported. Any folder that can't be listed fails the whole
// walk, so a flaky share never makes books look missing; so does a root that isn't there or
// is empty (LibraryFolder.IsEmpty), which is what a share that isn't mounted leaves.
public sealed class LibraryWalker
{
    private readonly IFileSystem _files;

    public LibraryWalker(IFileSystem files)
    {
        _files = files;
    }

    // allowEmpty: an empty root is walked like any other (a forced scan), finding nothing.
    public WalkResult Walk(string root, LibraryType type = LibraryType.Books, bool allowEmpty = false)
    {
        WalkResult result = new WalkResult();
        if (!_files.DirectoryExists(root))
        {
            result.Status = WalkStatus.RootMissing;
        }
        else
        {
            try
            {
                if (!allowEmpty && LibraryFolder.IsEmpty(_files, root))
                {
                    result.Status = WalkStatus.RootEmpty;
                }
                else
                {
                    WalkFolder(root, "", type, result.Files);
                    result.Files.Sort((a, b) => string.CompareOrdinal(a.RelativePath, b.RelativePath));
                    result.Status = WalkStatus.Complete;
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                result.Files.Clear();
                result.Status = WalkStatus.Failed;
                result.Error = e.Message;
            }
        }
        return result;
    }

    // Iterative, so deep trees can't overflow the stack.
    private void WalkFolder(string root, string start, LibraryType type, List<FoundFile> found)
    {
        Stack<string> folders = new Stack<string>();
        folders.Push(start);
        while (folders.Count > 0)
        {
            string relative = folders.Pop();
            string full = relative.Length == 0 ? root : Path.Combine(root, relative);
            foreach (FileDetails file in _files.ListFiles(full))
            {
                FoundFileKind? kind = FileClassifier.Classify(file.Name, type, out string problem);
                if (kind == FoundFileKind.Book && type == LibraryType.Comics)
                {
                    problem = ComicNaming.Parse(Join(relative, file.Name), null).Problem;
                    kind = problem == null ? kind : FoundFileKind.Unsupported;
                }
                if (kind != null)
                {
                    found.Add(new FoundFile
                    {
                        RelativePath = Join(relative, file.Name),
                        SizeBytes = file.SizeBytes,
                        ModifiedAt = file.ModifiedAt,
                        Kind = kind.Value,
                        Problem = problem,
                    });
                }
            }
            foreach (FileDetails folder in _files.ListDirectories(full))
            {
                if (!FileClassifier.IsHidden(folder.Name))
                {
                    folders.Push(Join(relative, folder.Name));
                }
            }
        }
    }

    private static string Join(string folder, string name)
    {
        return folder.Length == 0 ? name : folder + "/" + name;
    }
}
