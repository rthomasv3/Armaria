using System;

namespace Armaria.Server.Formats;

// The file claims a format but its structure is broken (missing OPF, truncated header).
public sealed class BookFormatException : Exception
{
    public BookFormatException(string message)
        : base(message)
    {
    }

    public BookFormatException(string message, Exception inner)
        : base(message, inner)
    {
    }
}
