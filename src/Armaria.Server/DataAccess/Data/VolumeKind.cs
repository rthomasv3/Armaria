namespace Armaria.Server.DataAccess.Data;

// The book.volume_kind column ('volume', 'issue'): whether a comic's volume number came from a
// volume marker (v01, Vol 01) or an issue marker (#001). Only labels use it ("Vol. 12" vs "#12");
// sorting and grouping treat an issue as the volume number.
public enum VolumeKind
{
    Volume,
    Issue,
}
