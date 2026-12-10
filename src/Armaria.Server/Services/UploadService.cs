using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Armaria.Server.DataAccess.Abstractions;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Logging.Abstractions;
using Armaria.Server.Scanning;
using Armaria.Server.Scanning.Models;
using Armaria.Server.Services.Abstractions;
using Armaria.Server.Services.Models;
using Armaria.Server.Storage;
using Armaria.Server.Storage.Abstractions;

namespace Armaria.Server.Services;

// Uploads on their way into a library. The bytes are staged inside the library, in a hidden
// .armaria-uploads folder at its root, so adding the file later is a move within the same
// folder tree, a full disk or a dropped share fails while the file is being sent, and the
// data folder never holds a book. The scanner and change detection skip hidden names.
//
// Which uploads exist is kept in memory only: a restart forgets them, and their files are
// swept with everything else left in that folder for a day.
public sealed class UploadService : IUploadService
{
    public const string FolderName = ".armaria-uploads";
    // 1 GB. Bigger files go on the share directly.
    public const long MaxFileBytes = 1024L * 1024 * 1024;
    // A file arrives in pieces this size: under the 20 MB that proxies are set up to allow
    // for cover uploads, and far under Cloudflare's 100 MB a request.
    public const int PieceBytes = 8 * 1024 * 1024;
    public const int MaxFileNameLength = 255;
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(24);

    private readonly object _lock = new object();
    private readonly Dictionary<string, StagedUpload> _uploads = new Dictionary<string, StagedUpload>(StringComparer.Ordinal);
    private readonly ILibraryRepository _libraries;
    private readonly IFileSystem _files;
    private readonly ILogService _log;
    private readonly TimeProvider _time;

    public UploadService(ILibraryRepository libraries, IFileSystem files, ILogService log, TimeProvider time)
    {
        _libraries = libraries;
        _files = files;
        _log = log;
        _time = time;
    }

    public UploadCheck Check(UserData user, long libraryId)
    {
        UploadCheck check = new UploadCheck();
        LibraryData library = _libraries.GetVisible(libraryId, user.Id);
        if (library != null)
        {
            check.Found = true;
            string probe = Path.Combine(StagingFolder(library), $"check-{NewId()}.tmp");
            try
            {
                RequireRoot(library);
                _files.WriteAllBytes(probe, Array.Empty<byte>());
                _files.DeleteFile(probe);
                check.Writable = true;
            }
            catch (Exception e) when (WriteProblems.IsWriteFailure(e))
            {
                check.Problem = WriteProblems.Of(e);
                check.Detail = e.Message;
                _log.Warn($"Library \"{library.Name}\": can't add files to {library.RootPath} ({e.Message}); uploads to it won't work");
            }
        }
        return check;
    }

    public UploadResult Start(UserData user, long deviceId, long libraryId, string fileName, long size)
    {
        UploadResult result = new UploadResult();
        LibraryData library = _libraries.GetVisible(libraryId, user.Id);
        string name = CleanFileName(fileName);
        string formatProblem = library == null || name == null ? null : FormatProblem(name, library.Type);
        if (library == null)
        {
            result.Status = UploadStatus.NotFound;
        }
        else if (name == null)
        {
            result.Status = UploadStatus.InvalidFileName;
        }
        else if (formatProblem != null)
        {
            result.Status = UploadStatus.WrongFormat;
            result.Detail = formatProblem;
        }
        else if (size <= 0 || size > MaxFileBytes)
        {
            result.Status = UploadStatus.InvalidSize;
        }
        else
        {
            CancelForDevice(user.Id, deviceId);
            string id = NewId();
            StagedUpload upload = new StagedUpload
            {
                Id = id,
                UserId = user.Id,
                DeviceId = deviceId,
                LibraryId = library.Id,
                FileName = name,
                Size = size,
                Path = Path.Combine(StagingFolder(library), id + ".part"),
                LastActivityAt = Now(),
            };
            try
            {
                RequireRoot(library);
                using (Stream created = _files.OpenAppend(upload.Path))
                {
                    // Made empty: its first piece is appended by Append.
                }
                lock (_lock)
                {
                    _uploads[id] = upload;
                }
                result.Status = UploadStatus.Success;
                result.Upload = upload;
            }
            catch (Exception e) when (WriteProblems.IsWriteFailure(e))
            {
                result.Status = UploadStatus.NotWritable;
                result.Problem = WriteProblems.Of(e);
                result.Detail = e.Message;
                _log.Warn($"Library \"{library.Name}\": {user.Username}'s upload couldn't start in {library.RootPath} ({e.Message})");
            }
        }
        return result;
    }

    public StagedUpload Get(UserData user, string id)
    {
        StagedUpload upload = null;
        lock (_lock)
        {
            if (id != null && _uploads.TryGetValue(id, out StagedUpload found) && found.UserId == user.Id)
            {
                upload = found;
            }
        }
        // Its library was removed, or taken from this user, since it started: the upload
        // ends there, and its staged file goes.
        if (upload != null && _libraries.GetVisible(upload.LibraryId, user.Id) == null)
        {
            Drop(upload);
            upload = null;
        }
        return upload;
    }

    public async Task<UploadResult> Append(UserData user, string id, long offset, Stream content, CancellationToken token)
    {
        UploadResult result = new UploadResult { Status = UploadStatus.NotFound };
        StagedUpload upload = Get(user, id);
        if (upload != null)
        {
            await upload.Gate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                // It may have been cancelled or replaced while this piece waited.
                if (Get(user, id) != null)
                {
                    result = await AppendPiece(user, upload, offset, content, token).ConfigureAwait(false);
                }
            }
            finally
            {
                upload.Gate.Release();
            }
        }
        return result;
    }

    public bool Cancel(UserData user, string id)
    {
        StagedUpload upload = Get(user, id);
        if (upload != null)
        {
            Drop(upload);
        }
        return upload != null;
    }

    public void Sweep(LibraryData library)
    {
        long cutoff = Now() - (long)Lifetime.TotalMilliseconds;
        List<StagedUpload> idle = new List<StagedUpload>();
        HashSet<string> active = new HashSet<string>(StringComparer.Ordinal);
        lock (_lock)
        {
            foreach (StagedUpload upload in _uploads.Values)
            {
                if (upload.LibraryId == library.Id && upload.LastActivityAt < cutoff)
                {
                    idle.Add(upload);
                }
                else
                {
                    active.Add(upload.Path);
                }
            }
        }
        int removed = idle.Count;
        foreach (StagedUpload upload in idle)
        {
            Drop(upload);
        }

        // Whatever else has been in there for a day: uploads from before a restart, a test
        // file from a check the server stopped in the middle of. An upload still going is
        // kept by what the server knows, not by the file's date, which is the share's clock.
        string folder = StagingFolder(library);
        try
        {
            foreach (FileDetails file in _files.ListFiles(folder))
            {
                string path = Path.Combine(folder, file.Name);
                if (file.ModifiedAt < cutoff && !active.Contains(path))
                {
                    _files.DeleteFile(path);
                    removed++;
                }
            }
        }
        catch (Exception e) when (WriteProblems.IsWriteFailure(e))
        {
            _log.Warn($"Library \"{library.Name}\": couldn't clear old uploads out of {folder} ({e.Message})");
        }
        if (removed > 0)
        {
            _log.Info($"Library \"{library.Name}\": removed {removed} unfinished upload(s) left for a day");
        }
    }

    // The gate is held: one piece at a time.
    private async Task<UploadResult> AppendPiece(UserData user, StagedUpload upload, long offset, Stream content, CancellationToken token)
    {
        UploadResult result = new UploadResult { Upload = upload };
        if (offset < 0 || offset > upload.Received)
        {
            result.Status = UploadStatus.WrongOffset;
        }
        else if (offset < upload.Received)
        {
            // Already here: the piece was sent again because its answer never arrived.
            result.Status = UploadStatus.Success;
        }
        else
        {
            // The whole piece is read before any of it is written, so a connection that drops
            // halfway leaves the staged file as it was.
            int room = (int)Math.Min(PieceBytes, upload.Size - upload.Received);
            byte[] buffer = ArrayPool<byte>.Shared.Rent(room + 1);
            try
            {
                int read = 0;
                int got = -1;
                while (got != 0 && read <= room)
                {
                    got = await content.ReadAsync(buffer.AsMemory(read, room + 1 - read), token).ConfigureAwait(false);
                    read += got;
                }
                FileDetails staged = _files.GetFile(upload.Path);
                if (read > room)
                {
                    result.Status = UploadStatus.PieceTooLarge;
                }
                else if (staged == null || staged.SizeBytes != upload.Received)
                {
                    // The staged file is gone or isn't what was written: nothing to add to.
                    Drop(upload);
                    result.Status = UploadStatus.NotFound;
                    result.Upload = null;
                }
                else
                {
                    Write(user, upload, buffer, read, result);
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }
        return result;
    }

    private void Write(UserData user, StagedUpload upload, byte[] buffer, int count, UploadResult result)
    {
        try
        {
            using (Stream file = _files.OpenAppend(upload.Path))
            {
                file.Write(buffer, 0, count);
            }
            upload.Received += count;
            upload.LastActivityAt = Now();
            result.Status = UploadStatus.Success;
        }
        catch (Exception e) when (WriteProblems.IsWriteFailure(e))
        {
            // Part of the piece may be on disk: the upload can't go on.
            Drop(upload);
            result.Status = UploadStatus.NotWritable;
            result.Problem = WriteProblems.Of(e);
            result.Detail = e.Message;
            result.Upload = null;
            _log.Warn($"{user.Username}'s upload of \"{upload.FileName}\" stopped: couldn't write to {upload.Path} ({e.Message})");
        }
    }

    private void CancelForDevice(long userId, long deviceId)
    {
        List<StagedUpload> earlier = new List<StagedUpload>();
        lock (_lock)
        {
            foreach (StagedUpload upload in _uploads.Values)
            {
                if (upload.UserId == userId && upload.DeviceId == deviceId)
                {
                    earlier.Add(upload);
                }
            }
        }
        foreach (StagedUpload upload in earlier)
        {
            Drop(upload);
        }
    }

    // Forgets the upload and deletes its staged file. A file that can't be deleted now is
    // left for the sweep.
    private void Drop(StagedUpload upload)
    {
        lock (_lock)
        {
            _uploads.Remove(upload.Id);
        }
        try
        {
            _files.DeleteFile(upload.Path);
        }
        catch (Exception e) when (WriteProblems.IsWriteFailure(e))
        {
            _log.Debug($"Couldn't delete the staged upload {upload.Path} ({e.Message}); the sweep will");
        }
    }

    // A share that isn't mounted must not get a folder made in its place.
    private void RequireRoot(LibraryData library)
    {
        if (!_files.DirectoryExists(library.RootPath))
        {
            throw new DirectoryNotFoundException($"The folder {library.RootPath} isn't there");
        }
    }

    // The name without surrounding spaces; null when it can't be a file's name (empty, too
    // long, a path, hidden, or with control characters in it).
    private static string CleanFileName(string fileName)
    {
        string name = (fileName ?? "").Trim();
        bool valid = name.Length > 0 && name.Length <= MaxFileNameLength && !FileClassifier.IsHidden(name)
            && name.IndexOfAny(new[] { '/', '\\' }) < 0;
        foreach (char c in name)
        {
            valid = valid && !char.IsControl(c);
        }
        return valid ? name : null;
    }

    // Why this library doesn't take a file with this name, going by its extension as the
    // scanner does; null when it does. What's inside is read once the file has arrived.
    private static string FormatProblem(string name, LibraryType type)
    {
        string problem = null;
        FoundFileKind? kind = FileClassifier.Classify(name, type, out string reason);
        if (kind == FoundFileKind.Unsupported)
        {
            problem = reason;
        }
        else if (kind == null)
        {
            problem = type == LibraryType.Comics
                ? "A Comics library takes CBZ and PDF files."
                : "A Books library takes EPUB, AZW3, MOBI and PDF files.";
        }
        return problem;
    }

    private static string StagingFolder(LibraryData library)
    {
        return Path.Combine(library.RootPath, FolderName);
    }

    private static string NewId()
    {
        return Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
    }

    private long Now()
    {
        return _time.GetUtcNow().ToUnixTimeMilliseconds();
    }
}
