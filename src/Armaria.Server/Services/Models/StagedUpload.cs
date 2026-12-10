using System.Threading;

namespace Armaria.Server.Services.Models;

// A file on its way into a library: its bytes are in the library's .armaria-uploads folder
// until it's added or cancelled. Kept in memory only, never in the database.
public sealed class StagedUpload
{
    // Random, and the only way to the upload: 32 hex characters.
    public string Id { get; set; }
    public long UserId { get; set; }
    public long DeviceId { get; set; }
    public long LibraryId { get; set; }
    // As the uploader's device named it ("Dune.epub").
    public string FileName { get; set; }
    // The whole file's size, said when the upload started.
    public long Size { get; set; }
    // How much of it has arrived.
    public long Received { get; set; }
    // Where the bytes are.
    public string Path { get; set; }
    // Unix milliseconds UTC; moves with every piece.
    public long LastActivityAt { get; set; }
    // One piece is written at a time.
    public SemaphoreSlim Gate { get; } = new SemaphoreSlim(1, 1);

    public bool Complete => Received == Size;

    // Set once the whole file has arrived and been read (under the gate): what the readers
    // found, its hashes, and its own cover made small. Read once, since hashing a large file
    // on a share takes a while and the preview is worked out again with every edit.
    public FileRead Read { get; set; }
    public UploadCover Cover { get; set; }
}
