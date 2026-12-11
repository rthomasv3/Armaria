using System.IO;

namespace Armaria.Server.Storage;

// A library's folder is empty although the library has files on record: most likely a share
// that isn't mounted, so nothing is written there.
public sealed class EmptyLibraryFolderException : IOException
{
    public EmptyLibraryFolderException(string message) : base(message)
    {
    }
}
