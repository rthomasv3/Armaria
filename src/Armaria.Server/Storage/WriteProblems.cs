using System;
using System.IO;

namespace Armaria.Server.Storage;

// Reads the reason out of a failed write. On Linux, where the server runs, an IOException
// that isn't one of .NET's own types carries the system's error number as its HResult.
public static class WriteProblems
{
    private const int NoSpace = 28;
    private const int ReadOnlyFileSystem = 30;
    private const int OverQuota = 122;

    public static bool IsWriteFailure(Exception exception)
    {
        return exception is IOException || exception is UnauthorizedAccessException;
    }

    public static WriteProblem Of(Exception exception)
    {
        WriteProblem problem = WriteProblem.Other;
        if (exception is EmptyLibraryFolderException)
        {
            problem = WriteProblem.Empty;
        }
        else if (exception is UnauthorizedAccessException)
        {
            problem = WriteProblem.NotAllowed;
        }
        else if (exception is DirectoryNotFoundException || exception is FileNotFoundException)
        {
            problem = WriteProblem.Missing;
        }
        else if (exception is IOException && exception.HResult == ReadOnlyFileSystem)
        {
            problem = WriteProblem.ReadOnly;
        }
        else if (exception is IOException && (exception.HResult == NoSpace || exception.HResult == OverQuota))
        {
            problem = WriteProblem.Full;
        }
        return problem;
    }
}
