using System;
using System.IO;
using System.Security.Cryptography;
using System.Collections.Generic;
using Armaria.Server.DataAccess.Abstractions;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Imaging;
using Armaria.Server.Services.Abstractions;
using Armaria.Server.Services.Models;
using Armaria.Server.Storage;
using Armaria.Server.Storage.Abstractions;

namespace Armaria.Server.Services;

// Covers live on disk as <public id>.jpg, <id>-600.jpg and <id>-300.jpg, made by the cover
// worker from the original, which waits in pending/<public id> until then. The public id is
// random (never a hash or database id), so cover URLs can be public and cached forever
// without revealing or enumerating anything.
public sealed class CoverService : ICoverService
{
    public static readonly TimeSpan OrphanMinimumAge = TimeSpan.FromHours(1);

    private readonly IFileSystem _fileSystem;
    private readonly ServerConfig _config;
    private readonly ICoverRepository _covers;
    private readonly TimeProvider _time;

    public CoverService(IFileSystem fileSystem, ServerConfig config, ICoverRepository covers, TimeProvider time)
    {
        _fileSystem = fileSystem;
        _config = config;
        _covers = covers;
        _time = time;
    }

    public CoverData StoreCover(byte[] image, CoverSource source)
    {
        CoverData cover = null;
        (int Width, int Height)? size = CoverProcessor.ReadFullSize(image);
        if (size != null)
        {
            string publicId = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
            _fileSystem.WriteAllBytes(PendingPath(publicId), image);
            cover = new CoverData { PublicId = publicId, Source = source, Width = size.Value.Width, Height = size.Value.Height };
        }
        return cover;
    }

    public bool MakeSizes(string publicId)
    {
        bool made = false;
        string pending = PendingPath(publicId);
        if (IsPublicId(publicId) && _fileSystem.FileExists(pending))
        {
            byte[] original;
            using (Stream stream = _fileSystem.OpenRead(pending))
            using (MemoryStream copy = new MemoryStream())
            {
                stream.CopyTo(copy);
                original = copy.ToArray();
            }
            ProcessedCover processed = CoverProcessor.Process(original);
            if (processed != null)
            {
                _fileSystem.WriteAllBytes(FilePath(publicId, CoverSize.Full), processed.Full);
                _fileSystem.WriteAllBytes(FilePath(publicId, CoverSize.Medium), processed.Medium);
                _fileSystem.WriteAllBytes(FilePath(publicId, CoverSize.Small), processed.Small);
                made = true;
            }
            _fileSystem.DeleteFile(pending);
        }
        return made;
    }

    public string GetCoverFile(string publicId, CoverSize size)
    {
        string path = null;
        if (IsPublicId(publicId))
        {
            string candidate = FilePath(publicId, size);
            path = _fileSystem.FileExists(candidate) ? candidate : null;
        }
        return path;
    }

    public int RemoveOrphans()
    {
        _covers.DeleteUnused();
        HashSet<string> known = _covers.GetPublicIds();
        HashSet<string> removed = new HashSet<string>(StringComparer.Ordinal);
        long cutoff = (_time.GetUtcNow() - OrphanMinimumAge).ToUnixTimeMilliseconds();
        foreach (FileDetails file in _fileSystem.ListFiles(_config.CoversDirectory))
        {
            string publicId = PublicIdOf(file.Name);
            if (publicId != null && !known.Contains(publicId) && file.ModifiedAt < cutoff)
            {
                _fileSystem.DeleteFile(Path.Combine(_config.CoversDirectory, file.Name));
                removed.Add(publicId);
            }
        }
        // Originals waiting for sizes are named by the bare public id.
        foreach (FileDetails file in _fileSystem.ListFiles(PendingDirectory))
        {
            if (IsPublicId(file.Name) && !known.Contains(file.Name) && file.ModifiedAt < cutoff)
            {
                _fileSystem.DeleteFile(Path.Combine(PendingDirectory, file.Name));
                removed.Add(file.Name);
            }
        }
        return removed.Count;
    }

    // "<id>.jpg", "<id>-600.jpg" or "<id>-300.jpg" -> the id; null for any other name, which
    // is never deleted.
    private static string PublicIdOf(string name)
    {
        string id = null;
        if (name.EndsWith(".jpg", StringComparison.Ordinal))
        {
            string stem = name.Substring(0, name.Length - 4);
            if (stem.EndsWith("-600", StringComparison.Ordinal) || stem.EndsWith("-300", StringComparison.Ordinal))
            {
                stem = stem.Substring(0, stem.Length - 4);
            }
            id = IsPublicId(stem) ? stem : null;
        }
        return id;
    }

    // Exactly 32 lowercase hex characters - also what keeps the id from naming any other file.
    public static bool IsPublicId(string value)
    {
        bool valid = value != null && value.Length == 32;
        for (int i = 0; valid && i < value.Length; i++)
        {
            valid = char.IsAsciiDigit(value[i]) || (value[i] >= 'a' && value[i] <= 'f');
        }
        return valid;
    }

    private string PendingDirectory => Path.Combine(_config.CoversDirectory, "pending");

    // The original as it came (any format Skia reads), named by the bare public id.
    private string PendingPath(string publicId)
    {
        return Path.Combine(PendingDirectory, publicId);
    }

    private string FilePath(string publicId, CoverSize size)
    {
        string suffix = size switch
        {
            CoverSize.Medium => "-600",
            CoverSize.Small => "-300",
            _ => "",
        };
        return Path.Combine(_config.CoversDirectory, publicId + suffix + ".jpg");
    }
}
