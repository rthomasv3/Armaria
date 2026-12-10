using System;
using System.Collections.Generic;
using System.IO;
using Armaria.Server.DataAccess.Abstractions;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services.Abstractions;
using Armaria.Server.Services.Models;
using Armaria.Server.Storage.Abstractions;

namespace Armaria.Server.Services;

public sealed class BookService : IBookService
{
    // Covers per library card's collage.
    private const int CollageCovers = 4;

    private readonly IBookRepository _books;
    private readonly ILibraryRepository _libraries;
    private readonly IFileSystem _fileSystem;

    public BookService(IBookRepository books, ILibraryRepository libraries, IFileSystem fileSystem)
    {
        _books = books;
        _libraries = libraries;
        _fileSystem = fileSystem;
    }

    public BookPageData ListBooks(BookQuery query, UserData user)
    {
        query.UserId = user.Id;
        return LibraryExists(query) ? _books.ListPage(query) : null;
    }

    public BookGroupsData ListGroups(BookQuery query, UserData user)
    {
        query.UserId = user.Id;
        return LibraryExists(query) ? _books.ListGroups(query) : null;
    }

    public List<BookSummaryData> ListByIds(List<long> ids, UserData user)
    {
        return _books.ListSummaries(ids, user.Id);
    }

    public Dictionary<long, BookEntryData> ListEntries(List<long> ids, UserData user)
    {
        return _books.ListEntries(ids, user.Id);
    }

    public List<BookSummaryData> Discover(UserData user, int limit)
    {
        return _books.ListRandomUnread(user.Id, limit);
    }

    public List<BookSummaryData> ContinueReading(UserData user, int limit)
    {
        return _books.ListContinueReading(user.Id, limit);
    }

    public List<BookSummaryData> NextInSeries(UserData user, int limit)
    {
        return _books.ListNextInSeries(user.Id, limit);
    }

    public List<BookSummaryData> ReadAgain(UserData user, int limit)
    {
        return _books.ListReadAgain(user.Id, limit);
    }

    public PersonSummaryData GetAuthor(long id, UserData user)
    {
        return _books.GetAuthor(id, user.Id);
    }

    public SeriesSummaryData GetSeries(long id, UserData user)
    {
        return _books.GetSeries(id, user.Id);
    }

    public List<LibraryStatsData> GetLibraryStats(UserData user)
    {
        return _books.GetLibraryStats(user.Id, CollageCovers);
    }

    public LibraryFacetsData GetFacets(long libraryId, UserData user)
    {
        return _libraries.GetVisible(libraryId, user.Id) == null ? null : _books.GetFacets(libraryId, user.Id);
    }

    public DownloadData GetDownload(long bookId, long fileId, UserData user)
    {
        DownloadData download = null;
        DownloadFileData file = _books.GetDownload(bookId, fileId, user.Id);
        string full = file == null ? null : InLibrary(file.LibraryRoot, file.RelativePath);
        if (full != null && _fileSystem.FileExists(full))
        {
            download = new DownloadData
            {
                FullPath = full,
                FileName = Path.GetFileName(full),
                ContentType = ContentType(file.Format),
                Sha256 = file.Sha256,
            };
        }
        return download;
    }

    public List<FileStateData> ListFileStates(List<long> fileIds, UserData user)
    {
        return _books.ListFileStates(fileIds, user.Id);
    }

    // The file's full path. The stored path is relative to the library; never follow it out
    // of there (null when it would).
    internal static string InLibrary(string libraryRoot, string relativePath)
    {
        string root = Path.GetFullPath(libraryRoot);
        string full = Path.GetFullPath(Path.Combine(root, relativePath));
        string rootWithSeparator = root.EndsWith(Path.DirectorySeparatorChar) ? root : root + Path.DirectorySeparatorChar;
        return full.StartsWith(rootWithSeparator, StringComparison.Ordinal) ? full : null;
    }

    // Registered types where there are any, so e-reader apps offer to open the file.
    internal static string ContentType(FileFormat format)
    {
        return format switch
        {
            FileFormat.Epub => "application/epub+zip",
            FileFormat.Azw3 => "application/vnd.amazon.ebook",
            FileFormat.Mobi => "application/x-mobipocket-ebook",
            FileFormat.Pdf => "application/pdf",
            FileFormat.Cbz => "application/vnd.comicbook+zip",
            _ => "application/octet-stream",
        };
    }

    // No library asked for, or one that's there and this user can see.
    private bool LibraryExists(BookQuery query)
    {
        return query.LibraryId == null || _libraries.GetVisible(query.LibraryId.Value, query.UserId) != null;
    }
}
