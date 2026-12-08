using System.Collections.Generic;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services.Abstractions;
using Armaria.Server.Services.Models;

namespace Armaria.UnitTests.Fakes;

public sealed class FakeCoverService : ICoverService
{
    public List<byte[]> Stored { get; } = new List<byte[]>();
    // Null = "can't decode".
    public CoverData NextCover { get; set; } = new CoverData { PublicId = new string('a', 32), Width = 300, Height = 450 };
    public bool Throw { get; set; }
    public Dictionary<string, string> Files { get; } = new Dictionary<string, string>();
    public int RemoveOrphansCalls { get; private set; }

    public CoverData StoreCover(byte[] image, CoverSource source)
    {
        if (Throw)
        {
            throw new System.InvalidOperationException("native failure");
        }
        Stored.Add(image);
        if (NextCover != null)
        {
            NextCover.Source = source;
        }
        return NextCover;
    }

    public string GetCoverFile(string publicId, CoverSize size)
    {
        return Files.GetValueOrDefault($"{publicId}:{size}");
    }

    public int RemoveOrphans()
    {
        RemoveOrphansCalls++;
        return 0;
    }

    public List<string> Made { get; } = new List<string>();
    // Public ids MakeSizes fails for (undecodable).
    public HashSet<string> Unreadable { get; } = new HashSet<string>();
    // Runs inside MakeSizes, e.g. to stop the worker part-way.
    public System.Action During { get; set; }

    public bool MakeSizes(string publicId)
    {
        During?.Invoke();
        if (publicId == "throw")
        {
            throw new System.IO.IOException("disk full");
        }
        Made.Add(publicId);
        return !Unreadable.Contains(publicId);
    }
}
