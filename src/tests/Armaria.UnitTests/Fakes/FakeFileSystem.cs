using System.Collections.Generic;
using System.IO;
using Armaria.Server.Storage;
using Armaria.Server.Storage.Abstractions;

namespace Armaria.UnitTests.Fakes;

// Thread-safe enough for LogService's background writer: every access takes the lock.
public sealed class FakeFileSystem : IFileSystem
{
    private readonly object _lock = new object();

    public HashSet<string> Directories { get; } = new HashSet<string>();
    public Dictionary<string, byte[]> Files { get; } = new Dictionary<string, byte[]>();
    // Modified times (Unix ms) by path; 1000 when not set.
    public Dictionary<string, long> ModifiedTimes { get; } = new Dictionary<string, long>();
    public bool FailAppend { get; set; }
    // Thrown by every write (WriteAllBytes, OpenAppend) while set: a read-only or full folder.
    public System.Exception WriteFailure { get; set; }
    // Listing any folder (or only this one, when set) throws.
    public bool FailList { get; set; }
    public string FailListFolder { get; set; }

    // A folder exists when it's in Directories or holds a file somewhere below it.
    public bool DirectoryExists(string path)
    {
        lock (_lock)
        {
            bool exists = Directories.Contains(path);
            string prefix = path.TrimEnd('/') + "/";
            foreach (string file in Files.Keys)
            {
                exists = exists || file.StartsWith(prefix, System.StringComparison.Ordinal);
            }
            return exists;
        }
    }

    public Stream OpenRead(string path)
    {
        lock (_lock)
        {
            return new MemoryStream(Files[path], writable: false);
        }
    }

    public FileDetails GetFile(string path)
    {
        lock (_lock)
        {
            return Files.TryGetValue(path, out byte[] data)
                ? new FileDetails { Name = Path.GetFileName(path), SizeBytes = data.Length, ModifiedAt = ModifiedTimes.GetValueOrDefault(path, 1000) }
                : null;
        }
    }

    public bool FileExists(string path)
    {
        lock (_lock)
        {
            return Files.ContainsKey(path);
        }
    }

    public void WriteAllBytes(string path, byte[] data)
    {
        lock (_lock)
        {
            if (WriteFailure != null)
            {
                throw WriteFailure;
            }
            Files[path] = data;
        }
    }

    public List<FileDetails> ListFiles(string directory)
    {
        lock (_lock)
        {
            ThrowIfListFails(directory);
            List<FileDetails> files = new List<FileDetails>();
            foreach (KeyValuePair<string, byte[]> file in Files)
            {
                if (Path.GetDirectoryName(file.Key) == directory)
                {
                    files.Add(new FileDetails { Name = Path.GetFileName(file.Key), SizeBytes = file.Value.Length, ModifiedAt = ModifiedTimes.GetValueOrDefault(file.Key, 1000) });
                }
            }
            return files;
        }
    }

    // Folders named in Directories, plus every folder that holds a file.
    public List<FileDetails> ListDirectories(string directory)
    {
        lock (_lock)
        {
            ThrowIfListFails(directory);
            HashSet<string> names = new HashSet<string>();
            string prefix = directory.TrimEnd('/') + "/";
            foreach (string path in AllFolders())
            {
                if (path.StartsWith(prefix, System.StringComparison.Ordinal))
                {
                    string rest = path.Substring(prefix.Length);
                    int slash = rest.IndexOf('/');
                    names.Add(slash < 0 ? rest : rest.Substring(0, slash));
                }
            }
            names.Remove("");
            List<FileDetails> folders = new List<FileDetails>();
            foreach (string name in names)
            {
                string path = prefix + name;
                folders.Add(new FileDetails { Name = name, ModifiedAt = ModifiedTimes.GetValueOrDefault(path, 1000) });
            }
            return folders;
        }
    }

    // Filesystem type by folder; FileSystemType when not set.
    public Dictionary<string, string> FileSystemTypes { get; } = new Dictionary<string, string>();
    public string FileSystemType { get; set; } = "ext4";
    public bool FailWatch { get; set; }
    public Dictionary<string, FakeWatch> Watches { get; } = new Dictionary<string, FakeWatch>();

    public string GetFileSystemType(string path)
    {
        return FileSystemTypes.GetValueOrDefault(path, FileSystemType);
    }

    public System.IDisposable Watch(string directory, System.Action<string> changed, System.Action<System.Exception> failed)
    {
        if (FailWatch)
        {
            throw new IOException("inotify limit reached");
        }
        FakeWatch watch = new FakeWatch { Changed = changed, Failed = failed };
        Watches[directory] = watch;
        return watch;
    }

    public sealed class FakeWatch : System.IDisposable
    {
        // Called with the path that changed, relative to the watched folder.
        public System.Action<string> Changed { get; set; }
        public System.Action<System.Exception> Failed { get; set; }
        public bool Disposed { get; private set; }

        public void Dispose()
        {
            Disposed = true;
        }
    }

    public void DeleteFile(string path)
    {
        lock (_lock)
        {
            Files.Remove(path);
        }
    }

    // Fails like every other write while WriteFailure is set, or only moves while MoveFailure is.
    public System.Exception MoveFailure { get; set; }

    public void MoveFile(string source, string destination)
    {
        lock (_lock)
        {
            if (WriteFailure != null || MoveFailure != null)
            {
                throw WriteFailure ?? MoveFailure;
            }
            if (!Files.TryGetValue(source, out byte[] data))
            {
                throw new FileNotFoundException("Could not find file", source);
            }
            if (Files.ContainsKey(destination))
            {
                throw new IOException($"The file '{destination}' already exists.");
            }
            Files[destination] = data;
            Files.Remove(source);
            if (ModifiedTimes.Remove(source, out long modified))
            {
                ModifiedTimes[destination] = modified;
            }
        }
    }

    public Stream OpenAppend(string path)
    {
        lock (_lock)
        {
            if (FailAppend)
            {
                throw new IOException("disk full");
            }
            if (WriteFailure != null)
            {
                throw WriteFailure;
            }
            if (!Files.ContainsKey(path))
            {
                Files[path] = new byte[0];
            }
            return new AppendStream(this, path);
        }
    }

    private IEnumerable<string> AllFolders()
    {
        foreach (string folder in Directories)
        {
            yield return folder;
        }
        foreach (string file in Files.Keys)
        {
            yield return Path.GetDirectoryName(file);
        }
    }

    private void ThrowIfListFails(string directory)
    {
        if (FailList && (FailListFolder == null || FailListFolder == directory))
        {
            throw new IOException("listing failed");
        }
    }

    // The text of a file written through OpenAppend.
    public string ReadText(string path)
    {
        lock (_lock)
        {
            return Files.TryGetValue(path, out byte[] data) ? System.Text.Encoding.UTF8.GetString(data) : null;
        }
    }

    private void Append(string path, byte[] buffer, int offset, int count)
    {
        lock (_lock)
        {
            byte[] existing = Files[path];
            byte[] combined = new byte[existing.Length + count];
            existing.CopyTo(combined, 0);
            System.Array.Copy(buffer, offset, combined, existing.Length, count);
            Files[path] = combined;
        }
    }

    private sealed class AppendStream : Stream
    {
        private readonly FakeFileSystem _owner;
        private readonly string _path;

        public AppendStream(FakeFileSystem owner, string path)
        {
            _owner = owner;
            _path = path;
        }

        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new System.NotSupportedException();
        public override long Position { get => throw new System.NotSupportedException(); set => throw new System.NotSupportedException(); }

        public override void Write(byte[] buffer, int offset, int count)
        {
            _owner.Append(_path, buffer, offset, count);
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            throw new System.NotSupportedException();
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new System.NotSupportedException();
        }

        public override void SetLength(long value)
        {
            throw new System.NotSupportedException();
        }
    }
}
