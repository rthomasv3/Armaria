using System;
using System.Collections.Generic;
using System.IO;
using Armaria.Server.Storage.Abstractions;

namespace Armaria.Server.Storage;

public sealed class FileSystem : IFileSystem
{
    public bool DirectoryExists(string path)
    {
        return Directory.Exists(path);
    }

    public Stream OpenRead(string path)
    {
        return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 81920, FileOptions.SequentialScan);
    }

    public FileDetails GetFile(string path)
    {
        FileInfo info = new FileInfo(path);
        return info.Exists ? ToDetails(info) : null;
    }

    public bool FileExists(string path)
    {
        return File.Exists(path);
    }

    public void WriteAllBytes(string path, byte[] data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllBytes(path, data);
    }

    public List<FileDetails> ListFiles(string directory)
    {
        List<FileDetails> files = new List<FileDetails>();
        DirectoryInfo info = new DirectoryInfo(directory);
        if (info.Exists)
        {
            foreach (FileInfo file in info.EnumerateFiles())
            {
                files.Add(ToDetails(file));
            }
        }
        return files;
    }

    public List<FileDetails> ListDirectories(string directory)
    {
        List<FileDetails> folders = new List<FileDetails>();
        DirectoryInfo info = new DirectoryInfo(directory);
        if (info.Exists)
        {
            foreach (DirectoryInfo child in info.EnumerateDirectories())
            {
                if (child.LinkTarget == null)
                {
                    folders.Add(new FileDetails
                    {
                        Name = child.Name,
                        ModifiedAt = new DateTimeOffset(child.LastWriteTimeUtc).ToUnixTimeMilliseconds(),
                    });
                }
            }
        }
        return folders;
    }

    public string GetFileSystemType(string path)
    {
        string type;
        try
        {
            type = new DriveInfo(path).DriveFormat;
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException)
        {
            type = null;
        }
        return type;
    }

    public IDisposable Watch(string directory, Action<string> changed, Action<Exception> failed)
    {
        FileSystemWatcher watcher = new FileSystemWatcher(directory)
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size,
        };
        watcher.Created += (_, e) => changed(e.Name);
        watcher.Changed += (_, e) => changed(e.Name);
        watcher.Deleted += (_, e) => changed(e.Name);
        watcher.Renamed += (_, e) =>
        {
            changed(e.OldName);
            changed(e.Name);
        };
        watcher.Error += (_, e) => failed(e.GetException());
        watcher.EnableRaisingEvents = true;
        return watcher;
    }

    public void DeleteFile(string path)
    {
        File.Delete(path);
    }

    public void MoveFile(string source, string destination)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destination));
        File.Move(source, destination, overwrite: false);
    }

    public Stream OpenAppend(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        return new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
    }

    private static FileDetails ToDetails(FileInfo info)
    {
        return new FileDetails
        {
            Name = info.Name,
            SizeBytes = info.Length,
            ModifiedAt = new DateTimeOffset(info.LastWriteTimeUtc).ToUnixTimeMilliseconds(),
        };
    }
}
