using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Microsoft.Data.Sqlite;
using Armaria.Server.DataAccess.Abstractions;
using Armaria.Server.DataAccess.Data;

namespace Armaria.Server.DataAccess;

public sealed class BookRepository : IBookRepository
{
    // The visibility rule, shared with search (BookVisibility).
    private const string HasPresentFile = BookVisibility.HasPresentFile;
    private const string VisibleBook = BookVisibility.VisibleBook;
    private const string VisibleLibraryOfEdition = BookVisibility.VisibleLibraryOfEdition;

    // The first author's sort name (by contributor order).
    private const string FirstAuthorSort = @"(SELECT p.sort_name FROM book_contributor c JOIN person p ON p.id = c.person_id
        WHERE c.book_id = b.id AND c.role = 'aut' ORDER BY c.ordinal LIMIT 1)";

    private const string EarliestYear = @"(SELECT MIN(e.published_year) FROM edition e
        WHERE e.book_id = b.id)";

    // Its position in the scoped series (or one of the same name in another library).
    private const string ScopedSeriesPosition = @"(SELECT MIN(bs.position) FROM book_series bs JOIN series s ON s.id = bs.series_id
        WHERE bs.book_id = b.id AND s.name = @seriesName COLLATE NOCASE)";

    // When this user last read the book, in any edition (null: never).
    private const string LastReadAt = @"(SELECT MAX(p.read_at) FROM progress p JOIN edition e ON e.id = p.edition_id
        WHERE p.user_id = @userId AND e.book_id = b.id)";

    private readonly ConnectionManager _connectionManager;

    public BookRepository(ConnectionManager connectionManager)
    {
        _connectionManager = connectionManager;
    }

    public BookPageData ListPage(BookQuery query)
    {
        BookPageData page = new BookPageData();
        using SqliteConnection connection = _connectionManager.CreateConnection();
        string seriesName = SeriesName(connection, query.SeriesId, query.UserId);
        if (query.SeriesId != null && seriesName == null)
        {
            // No such series for this user: no books, and like any first page it says so.
            page.Total = query.Offset == 0 ? 0 : null;
            return page;
        }

        // The total comes with the first page only: the grid sizes itself from it, and
        // counting means checking every book again.
        string rows = RowsCte(query);
        if (query.Offset == 0)
        {
            string countSql = query.Group == BookGrouping.None
                ? $"SELECT COUNT(*) FROM book b WHERE {Where(query)}"
                : rows + "SELECT COUNT(*) FROM rows";
            using SqliteCommand count = Command(connection, countSql, query, seriesName);
            page.Total = (int)(long)count.ExecuteScalar();
        }
        else
        {
            page.Total = null;
        }

        List<(long Id, string GroupKey)> slice = new List<(long, string)>();
        string direction = query.Descending ? "DESC" : "ASC";
        string sliceSql = query.Group == BookGrouping.None
            ? UngroupedSlice(query, direction)
            : rows + $@"
                SELECT id, gkey FROM rows
                ORDER BY (gkey IS NULL), gsort COLLATE NOCASE, gkey,
                         (sort_key IS NULL), sort_key COLLATE NOCASE {direction}, sort_title COLLATE NOCASE, id
                LIMIT @limit OFFSET @offset";
        using (SqliteCommand select = Command(connection, sliceSql, query, seriesName))
        {
            select.Parameters.AddWithValue("@limit", query.Limit);
            select.Parameters.AddWithValue("@offset", query.Offset);
            using SqliteDataReader reader = select.ExecuteReader();
            while (reader.Read())
            {
                slice.Add((reader.GetInt64(0), reader.IsDBNull(1) ? null : ReadKey(reader, 1)));
            }
        }

        Dictionary<long, BookSummaryData> details = ReadSummaries(connection, Ids(slice), query.UserId);
        foreach ((long id, string groupKey) in slice)
        {
            BookSummaryData book = Copy(details[id]);
            book.GroupKey = query.Group == BookGrouping.None ? null : groupKey ?? NoGroupKey;
            page.Books.Add(book);
        }
        return page;
    }

    public BookGroupsData ListGroups(BookQuery query)
    {
        BookGroupsData groups = new BookGroupsData();
        using SqliteConnection connection = _connectionManager.CreateConnection();
        string seriesName = SeriesName(connection, query.SeriesId, query.UserId);
        if (query.SeriesId != null && seriesName == null)
        {
            return groups;
        }

        using SqliteCommand select = Command(connection, RowsCte(query) + @"
            SELECT gkey, MIN(gid), MIN(gname), COUNT(*) FROM rows
            GROUP BY gkey
            ORDER BY (gkey IS NULL), MIN(gsort) COLLATE NOCASE, gkey", query, seriesName);
        using SqliteDataReader reader = select.ExecuteReader();
        while (reader.Read())
        {
            BookGroupData group = new BookGroupData
            {
                Key = reader.IsDBNull(0) ? NoGroupKey : ReadKey(reader, 0),
                Id = reader.IsDBNull(1) ? null : reader.GetInt64(1),
                Name = reader.IsDBNull(2) ? null : reader.GetString(2),
                Count = reader.GetInt32(3),
            };
            groups.Groups.Add(group);
            groups.Total += group.Count;
        }
        return groups;
    }

    public List<BookSummaryData> ListRandomUnread(long userId, int limit)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        List<(long, string)> picked = new List<(long, string)>();
        BookQuery query = new BookQuery { UserId = userId };
        using (SqliteCommand select = Command(connection, $@"
            SELECT b.id FROM book b
            WHERE {VisibleBook}
              AND NOT EXISTS (SELECT 1 FROM reading_status rs WHERE rs.user_id = @userId AND rs.book_id = b.id
                              AND rs.status <> 'unread')
            ORDER BY random() LIMIT @limit", query, null))
        {
            select.Parameters.AddWithValue("@limit", limit);
            using SqliteDataReader reader = select.ExecuteReader();
            while (reader.Read())
            {
                picked.Add((reader.GetInt64(0), null));
            }
        }

        Dictionary<long, BookSummaryData> details = ReadSummaries(connection, Ids(picked), userId);
        List<BookSummaryData> books = new List<BookSummaryData>();
        foreach ((long id, string _) in picked)
        {
            books.Add(details[id]);
        }
        return books;
    }

    // Continue Reading: books in progress, the most recently read first.
    public List<BookSummaryData> ListContinueReading(long userId, int limit)
    {
        return ListInOrder($@"
            SELECT b.id FROM reading_status rs JOIN book b ON b.id = rs.book_id
            WHERE rs.user_id = @userId AND rs.status = 'in_progress' AND {VisibleBook}
            ORDER BY {LastReadAt} DESC, rs.changed_at DESC, b.id
            LIMIT @limit", userId, limit);
    }

    // Next in Series: for each series with a finished book that has a position, the first book
    // positioned after the highest finished one, if it's unread. When that book is in
    // progress the series offers nothing (it's in Continue Reading). Books without a
    // position are never picked. The series with the most recent finish comes first; a
    // book that's next in two series is listed once.
    // Comics go by series edition instead: the numbered
    // book after the highest finished one in reading order (volume, then chapter; see
    // ComicRepository.CompareReadingOrder), the same unread rule.
    public List<BookSummaryData> ListNextInSeries(long userId, int limit)
    {
        return ListInOrder($@"
            WITH finished AS (
                SELECT bs.series_id, MAX(bs.position) AS position, MAX(rs.changed_at) AS finished_at
                FROM reading_status rs JOIN book_series bs ON bs.book_id = rs.book_id
                WHERE rs.user_id = @userId AND rs.status = 'finished' AND bs.position IS NOT NULL
                GROUP BY bs.series_id
            ),
            comic_finished AS (
                SELECT b.series_edition_id AS seid, MAX(rs.changed_at) AS finished_at
                FROM reading_status rs JOIN book b ON b.id = rs.book_id
                WHERE rs.user_id = @userId AND rs.status = 'finished' AND b.series_edition_id IS NOT NULL
                  AND (b.volume_number IS NOT NULL OR b.chapter_number IS NOT NULL)
                GROUP BY b.series_edition_id
            ),
            comic_order AS (
                SELECT b.id, b.series_edition_id AS seid,
                       ROW_NUMBER() OVER (PARTITION BY b.series_edition_id
                           ORDER BY (b.volume_number IS NULL), b.volume_number, (b.chapter_number IS NULL), b.chapter_number, b.id) AS rn
                FROM book b
                WHERE b.series_edition_id IN (SELECT seid FROM comic_finished)
                  AND (b.volume_number IS NOT NULL OR b.chapter_number IS NOT NULL) AND {VisibleBook}
            ),
            picks AS (
                SELECT f.finished_at,
                       (SELECT b.id FROM book_series bs JOIN book b ON b.id = bs.book_id
                        WHERE bs.series_id = f.series_id AND bs.position > f.position AND {VisibleBook}
                        ORDER BY bs.position, b.sort_title COLLATE NOCASE, b.id LIMIT 1) AS book_id
                FROM finished f
                UNION ALL
                SELECT f.finished_at,
                       (SELECT o.id FROM comic_order o
                        WHERE o.seid = f.seid AND o.rn > (SELECT MAX(d.rn) FROM comic_order d
                            JOIN reading_status rs ON rs.book_id = d.id AND rs.user_id = @userId AND rs.status = 'finished'
                            WHERE d.seid = f.seid)
                        ORDER BY o.rn LIMIT 1)
                FROM comic_finished f
            )
            SELECT n.book_id FROM picks n
            WHERE n.book_id IS NOT NULL
              AND NOT EXISTS (SELECT 1 FROM reading_status rs WHERE rs.user_id = @userId AND rs.book_id = n.book_id
                              AND rs.status <> 'unread')
            GROUP BY n.book_id
            ORDER BY MAX(n.finished_at) DESC, n.book_id
            LIMIT @limit", userId, limit);
    }

    // Read Again: finished books, the one finished longest ago first.
    public List<BookSummaryData> ListReadAgain(long userId, int limit)
    {
        return ListInOrder($@"
            SELECT b.id FROM reading_status rs JOIN book b ON b.id = rs.book_id
            WHERE rs.user_id = @userId AND rs.status = 'finished' AND {VisibleBook}
            ORDER BY rs.changed_at, b.id
            LIMIT @limit", userId, limit);
    }

    // The books a query of ids picks (@userId, @limit), in its order.
    private List<BookSummaryData> ListInOrder(string sql, long userId, int limit)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        List<long> ids = new List<long>();
        using (SqliteCommand select = Command(connection, sql, new BookQuery { UserId = userId }, null))
        {
            select.Parameters.AddWithValue("@limit", limit);
            using SqliteDataReader reader = select.ExecuteReader();
            while (reader.Read())
            {
                ids.Add(reader.GetInt64(0));
            }
        }

        Dictionary<long, BookSummaryData> details = ReadSummaries(connection, ids, userId);
        return ids.ConvertAll(id => details[id]);
    }

    public List<BookSummaryData> ListSummaries(List<long> ids, long userId)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        List<long> visible = new List<long>();
        if (ids.Count > 0)
        {
            // Ids are integers, so listing them inline is safe.
            string idList = string.Join(",", ids.ConvertAll(id => id.ToString(CultureInfo.InvariantCulture)));
            using SqliteCommand select = Command(connection, $"SELECT b.id FROM book b WHERE b.id IN ({idList}) AND {VisibleBook}",
                new BookQuery { UserId = userId }, null);
            using SqliteDataReader reader = select.ExecuteReader();
            while (reader.Read())
            {
                visible.Add(reader.GetInt64(0));
            }
        }

        Dictionary<long, BookSummaryData> details = ReadSummaries(connection, visible, userId);
        List<BookSummaryData> books = new List<BookSummaryData>();
        foreach (long id in ids)
        {
            if (details.TryGetValue(id, out BookSummaryData book))
            {
                books.Add(book);
            }
        }
        return books;
    }

    public HashSet<long> GetVisibleIds(IReadOnlyCollection<long> ids, long userId)
    {
        HashSet<long> visible = new HashSet<long>();
        List<long> all = new List<long>(ids);
        using SqliteConnection connection = _connectionManager.CreateConnection();
        // Ids are integers, so listing them inline is safe; in chunks to keep the SQL small.
        for (int start = 0; start < all.Count; start += 1000)
        {
            List<long> chunk = all.GetRange(start, Math.Min(1000, all.Count - start));
            string idList = string.Join(",", chunk.ConvertAll(id => id.ToString(CultureInfo.InvariantCulture)));
            using SqliteCommand select = Command(connection, $"SELECT b.id FROM book b WHERE b.id IN ({idList}) AND {VisibleBook}",
                new BookQuery { UserId = userId, IncludeMissing = true }, null);
            using SqliteDataReader reader = select.ExecuteReader();
            while (reader.Read())
            {
                visible.Add(reader.GetInt64(0));
            }
        }
        return visible;
    }

    public PersonSummaryData GetAuthor(long personId, long userId)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteCommand select = Command(connection, $@"
            SELECT p.id, p.name,
                   (SELECT COUNT(*) FROM book b
                    WHERE b.id IN (SELECT c.book_id FROM book_contributor c WHERE c.person_id = p.id AND c.role = 'aut')
                      AND {VisibleBook})
            FROM person p WHERE p.id = @personId", new BookQuery { UserId = userId }, null);
        select.Parameters.AddWithValue("@personId", personId);
        using SqliteDataReader reader = select.ExecuteReader();
        PersonSummaryData person = null;
        if (reader.Read() && reader.GetInt32(2) > 0)
        {
            person = new PersonSummaryData { Id = reader.GetInt64(0), Name = reader.GetString(1), BookCount = reader.GetInt32(2) };
        }
        return person;
    }

    public SeriesSummaryData GetSeries(long seriesId, long userId)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        string seriesName = SeriesName(connection, seriesId, userId);
        if (seriesName == null)
        {
            return null;
        }

        BookQuery query = new BookQuery { UserId = userId };
        const string InSeries = @"b.id IN (SELECT bs.book_id FROM book_series bs JOIN series s ON s.id = bs.series_id
            WHERE s.name = @seriesName COLLATE NOCASE)";
        SeriesSummaryData series = null;
        using (SqliteCommand count = Command(connection, $"SELECT COUNT(*) FROM book b WHERE {VisibleBook} AND {InSeries}", query, seriesName))
        {
            int books = (int)(long)count.ExecuteScalar();
            if (books > 0)
            {
                series = new SeriesSummaryData { Id = seriesId, Name = seriesName, BookCount = books };
            }
        }

        if (series != null)
        {
            using SqliteCommand select = Command(connection, $@"
                SELECT p.id, p.name, COUNT(*) AS books FROM book b
                JOIN book_contributor c ON c.book_id = b.id AND c.role = 'aut'
                JOIN person p ON p.id = c.person_id
                WHERE {VisibleBook} AND {InSeries}
                GROUP BY p.id
                ORDER BY books DESC, p.sort_name COLLATE NOCASE", query, seriesName);
            using SqliteDataReader reader = select.ExecuteReader();
            while (reader.Read())
            {
                series.Authors.Add(new PersonRefData { Id = reader.GetInt64(0), Name = reader.GetString(1) });
            }
        }
        return series;
    }

    public List<LibraryStatsData> GetLibraryStats(long userId, int coversPerLibrary)
    {
        List<LibraryStatsData> stats = new List<LibraryStatsData>();
        using SqliteConnection connection = _connectionManager.CreateConnection();
        BookQuery query = new BookQuery { UserId = userId };
        using (SqliteCommand select = Command(connection, $@"
            SELECT l.id, (SELECT COUNT(*) FROM book b WHERE b.library_id = l.id AND {VisibleBook})
            FROM library l ORDER BY l.id", query, null))
        using (SqliteDataReader reader = select.ExecuteReader())
        {
            while (reader.Read())
            {
                stats.Add(new LibraryStatsData { LibraryId = reader.GetInt64(0), BookCount = reader.GetInt32(1) });
            }
        }

        // The newest books with a ready cover, a few per library: walking the date-added
        // index backwards stops as soon as there are enough.
        foreach (LibraryStatsData item in stats)
        {
            using SqliteCommand select = Command(connection, $@"
                SELECT c.public_id FROM book b
                JOIN cover c ON c.id = ({CoverIdOf("b.id")})
                WHERE +b.library_id = @libraryId AND {VisibleBook}
                ORDER BY b.created_at DESC, b.id DESC
                LIMIT @covers", new BookQuery { UserId = userId, LibraryId = item.LibraryId }, null);
            select.Parameters.AddWithValue("@covers", coversPerLibrary);
            using SqliteDataReader reader = select.ExecuteReader();
            while (reader.Read())
            {
                item.CoverPublicIds.Add(reader.GetString(0));
            }
        }
        return stats;
    }

    public LibraryFacetsData GetFacets(long libraryId, long userId)
    {
        LibraryFacetsData facets = new LibraryFacetsData();
        using SqliteConnection connection = _connectionManager.CreateConnection();
        // The visible books are found once, then both counts are taken from them.
        using SqliteCommand select = Command(connection, $@"
            WITH v AS MATERIALIZED (SELECT b.id FROM book b WHERE +b.library_id = @libraryId AND {VisibleBook})
            SELECT 0, g.name, COUNT(*) FROM v
            JOIN book_genre bg ON bg.book_id = v.id JOIN genre g ON g.id = bg.genre_id
            GROUP BY g.id
            UNION ALL
            SELECT 1, t.name, COUNT(*) FROM v
            JOIN book_tag bt ON bt.book_id = v.id JOIN tag t ON t.id = bt.tag_id
            GROUP BY t.id
            ORDER BY 1, 2 COLLATE NOCASE", new BookQuery { UserId = userId, LibraryId = libraryId }, null);
        using SqliteDataReader reader = select.ExecuteReader();
        while (reader.Read())
        {
            FacetData facet = new FacetData { Name = reader.GetString(1), Count = reader.GetInt32(2) };
            (reader.GetInt32(0) == 0 ? facets.Genres : facets.Tags).Add(facet);
        }
        return facets;
    }

    public DownloadFileData GetDownload(long bookId, long fileId, long userId)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteCommand select = Command(connection, $@"
            SELECT l.root_path, s.relative_path, f.format, s.size_bytes, s.sha256
            FROM file f
            JOIN edition e ON e.id = f.edition_id
            JOIN stored_file s ON s.id = f.stored_file_id
            JOIN library l ON l.id = s.library_id
            WHERE f.id = @fileId AND e.book_id = @bookId AND {VisibleLibraryOfEdition} AND s.missing_since IS NULL",
            new BookQuery { UserId = userId }, null);
        select.Parameters.AddWithValue("@fileId", fileId);
        select.Parameters.AddWithValue("@bookId", bookId);
        using SqliteDataReader reader = select.ExecuteReader();
        DownloadFileData file = null;
        if (reader.Read())
        {
            file = new DownloadFileData
            {
                LibraryRoot = reader.GetString(0),
                RelativePath = reader.GetString(1),
                Format = MetadataRepository.ParseFormat(reader.GetString(2)),
                SizeBytes = reader.GetInt64(3),
                Sha256 = reader.GetString(4),
            };
        }
        return file;
    }

    public Dictionary<long, BookEntryData> ListEntries(List<long> ids, long userId)
    {
        Dictionary<long, BookEntryData> entries = new Dictionary<long, BookEntryData>();
        if (ids.Count == 0)
        {
            return entries;
        }
        using SqliteConnection connection = _connectionManager.CreateConnection();
        // Ids are integers, so listing them inline is safe.
        string idList = string.Join(",", ids.ConvertAll(id => id.ToString(CultureInfo.InvariantCulture)));
        using (SqliteCommand books = Command(connection, $"SELECT id, description, updated_at FROM book WHERE id IN ({idList})",
            new BookQuery { UserId = userId }, null))
        using (SqliteDataReader reader = books.ExecuteReader())
        {
            while (reader.Read())
            {
                entries[reader.GetInt64(0)] = new BookEntryData
                {
                    BookId = reader.GetInt64(0),
                    Description = reader.IsDBNull(1) ? null : reader.GetString(1),
                    UpdatedAt = reader.GetInt64(2),
                };
            }
        }
        using SqliteCommand files = Command(connection, $@"
            SELECT e.book_id, f.id, e.id, e.name, f.format, s.size_bytes,
                   (SELECT COUNT(*) FROM stored_file_resource r WHERE r.stored_file_id = s.id),
                   CASE WHEN rs.status = 'in_progress' THEN p.resource_index END,
                   CASE WHEN rs.status = 'in_progress' THEN p.read_at END,
                   {LibraryRepository.TypeOfFile}
            FROM file f
            JOIN edition e ON e.id = f.edition_id
            JOIN stored_file s ON s.id = f.stored_file_id
            LEFT JOIN progress p ON p.user_id = @userId AND p.edition_id = e.id AND p.file_id = f.id
            LEFT JOIN reading_status rs ON rs.user_id = @userId AND rs.book_id = e.book_id
            WHERE e.book_id IN ({idList}) AND {VisibleLibraryOfEdition} AND s.missing_since IS NULL
            ORDER BY e.book_id, e.id,
                     CASE f.format WHEN 'epub' THEN CASE WHEN {LibraryRepository.TypeOfFile} = 'comics' THEN 3.5 ELSE 0 END
                         WHEN 'azw3' THEN 1 WHEN 'mobi' THEN 2 WHEN 'cbz' THEN 3 ELSE 4 END,
                     f.id",
            new BookQuery { UserId = userId }, null);
        using SqliteDataReader fileReader = files.ExecuteReader();
        while (fileReader.Read())
        {
            if (entries.TryGetValue(fileReader.GetInt64(0), out BookEntryData entry))
            {
                entry.Files.Add(new EntryFileData
                {
                    FileId = fileReader.GetInt64(1),
                    EditionId = fileReader.GetInt64(2),
                    EditionName = fileReader.GetString(3),
                    Format = MetadataRepository.ParseFormat(fileReader.GetString(4)),
                    LibraryType = LibraryRepository.FromDbValue(fileReader.GetString(9)),
                    SizeBytes = fileReader.GetInt64(5),
                    ResourceCount = fileReader.GetInt32(6),
                    LastReadPage = fileReader.IsDBNull(7) ? null : fileReader.GetInt32(7),
                    LastReadAt = fileReader.IsDBNull(8) ? null : fileReader.GetInt64(8),
                });
            }
        }
        return entries;
    }

        public List<FileStateData> ListFileStates(List<long> fileIds, long userId)
    {
        List<FileStateData> files = new List<FileStateData>();
        if (fileIds.Count == 0)
        {
            return files;
        }
        using SqliteConnection connection = _connectionManager.CreateConnection();
        // Ids are integers, so listing them inline is safe.
        string idList = string.Join(",", fileIds.ConvertAll(id => id.ToString(CultureInfo.InvariantCulture)));
        using SqliteCommand select = Command(connection, $@"
            SELECT f.id, e.book_id, e.id, s.sha256, s.missing_since IS NOT NULL
            FROM file f
            JOIN edition e ON e.id = f.edition_id
            JOIN stored_file s ON s.id = f.stored_file_id
            WHERE f.id IN ({idList}) AND {VisibleLibraryOfEdition}",
            new BookQuery { UserId = userId }, null);
        using SqliteDataReader reader = select.ExecuteReader();
        while (reader.Read())
        {
            files.Add(new FileStateData
            {
                FileId = reader.GetInt64(0),
                BookId = reader.GetInt64(1),
                EditionId = reader.GetInt64(2),
                Sha256 = reader.GetString(3),
                Missing = reader.GetBoolean(4),
            });
        }
        return files;
    }

    public ComicFileData GetComicFile(long bookId, long fileId, long userId)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteCommand select = Command(connection, $@"
            SELECT s.id, l.root_path, s.relative_path, f.format, s.sha256,
                COALESCE(b.reading_direction, se.reading_direction), e.id,
                (SELECT COUNT(*) FROM stored_file_resource r WHERE r.stored_file_id = s.id), l.type
            FROM file f
            JOIN edition e ON e.id = f.edition_id
            JOIN book b ON b.id = e.book_id
            LEFT JOIN series_edition se ON se.id = b.series_edition_id
            JOIN stored_file s ON s.id = f.stored_file_id
            JOIN library l ON l.id = s.library_id
            WHERE f.id = @fileId AND e.book_id = @bookId AND {VisibleLibraryOfEdition} AND s.missing_since IS NULL",
            new BookQuery { UserId = userId }, null);
        select.Parameters.AddWithValue("@fileId", fileId);
        select.Parameters.AddWithValue("@bookId", bookId);
        using SqliteDataReader reader = select.ExecuteReader();
        ComicFileData file = null;
        if (reader.Read())
        {
            file = new ComicFileData
            {
                StoredFileId = reader.GetInt64(0),
                LibraryRoot = reader.GetString(1),
                RelativePath = reader.GetString(2),
                Format = MetadataRepository.ParseFormat(reader.GetString(3)),
                Sha256 = reader.GetString(4),
                ReadingDirection = ImportRepository.ReadingDirectionFromDbValue(reader.IsDBNull(5) ? null : reader.GetString(5)),
                EditionId = reader.GetInt64(6),
                PageCount = reader.GetInt32(7),
                LibraryType = LibraryRepository.FromDbValue(reader.GetString(8)),
            };
        }
        return file;
    }

    public List<ComicPageData> ListComicPages(long storedFileId)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteCommand select = connection.CreateCommand();
        select.CommandText = $@"SELECT {ComicPageColumns} FROM stored_file_resource
            WHERE stored_file_id = @storedFileId ORDER BY resource_index";
        select.Parameters.AddWithValue("@storedFileId", storedFileId);
        using SqliteDataReader reader = select.ExecuteReader();
        List<ComicPageData> pages = new List<ComicPageData>();
        while (reader.Read())
        {
            pages.Add(ReadComicPage(reader));
        }
        return pages;
    }

    public ComicPageData GetComicPage(long storedFileId, int index)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteCommand select = connection.CreateCommand();
        select.CommandText = $@"SELECT {ComicPageColumns} FROM stored_file_resource
            WHERE stored_file_id = @storedFileId AND resource_index = @index";
        select.Parameters.AddWithValue("@storedFileId", storedFileId);
        select.Parameters.AddWithValue("@index", index);
        using SqliteDataReader reader = select.ExecuteReader();
        return reader.Read() ? ReadComicPage(reader) : null;
    }

    private const string ComicPageColumns = "resource_index, entry_name, width, height, double_page";

    private static ComicPageData ReadComicPage(SqliteDataReader reader)
    {
        return new ComicPageData
        {
            Index = reader.GetInt32(0),
            EntryName = reader.IsDBNull(1) ? null : reader.GetString(1),
            Width = reader.IsDBNull(2) ? 0 : reader.GetInt32(2),
            Height = reader.IsDBNull(3) ? 0 : reader.GetInt32(3),
            DoublePage = reader.GetInt64(4) != 0,
        };
    }

    // The group key for books with no series / author / genre.
    public const string NoGroupKey = "none";

    // Two CTEs: "books" (the filtered, visible books and their sort key) and "rows" (one
    // row per book, or per (group, book) when grouped), with the columns every listing
    // query reads: id, sort_title, sort_key, gkey, gid, gname, gsort.
    private static string RowsCte(BookQuery query)
    {
        string where = Where(query);
        string sortKey = query.Sort switch
        {
            BookSort.Author => FirstAuthorSort,
            BookSort.Published => EarliestYear,
            BookSort.Added => "b.created_at",
            BookSort.LastRead => LastReadAt,
            BookSort.Series when query.SeriesId != null => ScopedSeriesPosition,
            // Title, and the series sort with no series to order by.
            _ => "b.sort_title",
        };

        // Grouped by series, the series sort means each row's position in its own group.
        string rowSortKey = query.Group == BookGrouping.Series && query.Sort == BookSort.Series ? "g_link.position" : "bk.sort_key";
        string groupJoin = query.Group switch
        {
            BookGrouping.Series => @"LEFT JOIN book_series g_link ON g_link.book_id = bk.id
                LEFT JOIN series g ON g.id = g_link.series_id",
            BookGrouping.Author => @"LEFT JOIN book_contributor g_link ON g_link.book_id = bk.id AND g_link.role = 'aut'
                LEFT JOIN person g ON g.id = g_link.person_id",
            BookGrouping.Genre => @"LEFT JOIN book_genre g_link ON g_link.book_id = bk.id
                LEFT JOIN genre g ON g.id = g_link.genre_id",
            _ => "",
        };
        // Same-named series in different libraries are one group, keyed by the folded name.
        string groupColumns = query.Group switch
        {
            BookGrouping.Series => "lower(g.name) AS gkey, g.id AS gid, g.name AS gname, MIN(g.sort_name) OVER (PARTITION BY lower(g.name)) AS gsort",
            BookGrouping.Author => "g.id AS gkey, g.id AS gid, g.name AS gname, g.sort_name AS gsort",
            BookGrouping.Genre => "g.id AS gkey, g.id AS gid, g.name AS gname, g.name AS gsort",
            _ => "NULL AS gkey, NULL AS gid, NULL AS gname, NULL AS gsort",
        };

        return $@"
            WITH books AS (
                SELECT b.id, b.sort_title, {sortKey} AS sort_key
                FROM book b
                WHERE {where}
            ),
            rows AS (
                SELECT bk.id, bk.sort_title, {rowSortKey} AS sort_key, {groupColumns}
                FROM books bk
                {groupJoin}
            )";
    }

    // Visible books in the query's scope and filters. Scopes and exact filters are
    // "b.id IN (...)" so SQLite starts from those few books instead of checking every one;
    // "+b.library_id" keeps the library index from beating the sort indexes (one library
    // is often nearly every book).
    private static string Where(BookQuery query)
    {
        StringBuilder where = new StringBuilder(VisibleBook);
        if (query.LibraryId != null)
        {
            where.Append(" AND +b.library_id = @libraryId");
        }
        if (query.AuthorId != null)
        {
            where.Append(" AND b.id IN (SELECT c.book_id FROM book_contributor c WHERE c.person_id = @authorId AND c.role = 'aut')");
        }
        if (query.SeriesId != null)
        {
            where.Append(@" AND b.id IN (SELECT bs.book_id FROM book_series bs JOIN series s ON s.id = bs.series_id
                WHERE s.name = @seriesName COLLATE NOCASE)");
        }
        if (!string.IsNullOrWhiteSpace(query.Text))
        {
            where.Append($@" AND ({NameFilter.Sql("b.title")}
                OR EXISTS (SELECT 1 FROM book_contributor c JOIN person p ON p.id = c.person_id
                           WHERE c.book_id = b.id AND c.role = 'aut' AND {NameFilter.Sql("p.name")})
                OR EXISTS (SELECT 1 FROM book_series bs JOIN series s ON s.id = bs.series_id
                           WHERE bs.book_id = b.id AND {NameFilter.Sql("s.name")}))");
        }
        if (!string.IsNullOrWhiteSpace(query.Genre))
        {
            where.Append(" AND b.id IN (SELECT bg.book_id FROM book_genre bg JOIN genre g ON g.id = bg.genre_id WHERE g.name = @genre)");
        }
        if (!string.IsNullOrWhiteSpace(query.Tag))
        {
            where.Append(" AND b.id IN (SELECT bt.book_id FROM book_tag bt JOIN tag t ON t.id = bt.tag_id WHERE t.name = @tag)");
        }
        return where.ToString();
    }

    // An ungrouped slice. Title and date-added orders match an index exactly, so SQLite
    // walks it and stops after the slice instead of sorting every book.
    private static string UngroupedSlice(BookQuery query, string direction)
    {
        string where = Where(query);
        string sql;
        if (query.Sort == BookSort.Title || (query.Sort == BookSort.Series && query.SeriesId == null))
        {
            sql = $@"SELECT b.id, NULL FROM book b WHERE {where}
                ORDER BY b.sort_title COLLATE NOCASE {direction}, b.id {direction}
                LIMIT @limit OFFSET @offset";
        }
        else if (query.Sort == BookSort.Added)
        {
            sql = $@"SELECT b.id, NULL FROM book b WHERE {where}
                ORDER BY b.created_at {direction}, b.id {direction}
                LIMIT @limit OFFSET @offset";
        }
        else
        {
            string key = query.Sort switch
            {
                BookSort.Author => FirstAuthorSort,
                BookSort.Published => EarliestYear,
                BookSort.LastRead => LastReadAt,
                _ => ScopedSeriesPosition,
            };
            sql = $@"SELECT id, NULL FROM (SELECT b.id, b.sort_title, {key} AS sort_key FROM book b WHERE {where})
                ORDER BY (sort_key IS NULL), sort_key COLLATE NOCASE {direction}, sort_title COLLATE NOCASE, id
                LIMIT @limit OFFSET @offset";
        }
        return sql;
    }

    // The cover of the first edition whose sizes are made.
    private static string CoverIdOf(string bookId)
    {
        return $@"SELECT e.cover_id FROM edition e JOIN cover cv ON cv.id = e.cover_id
            WHERE e.book_id = {bookId} AND cv.processed_at IS NOT NULL
            ORDER BY e.id LIMIT 1";
    }

    // Title, cover, missing flag, reading status and progress, authors and series for
    // these books.
    internal static Dictionary<long, BookSummaryData> ReadSummaries(SqliteConnection connection, List<long> ids, long userId)
    {
        Dictionary<long, BookSummaryData> byId = new Dictionary<long, BookSummaryData>();
        if (ids.Count == 0)
        {
            return byId;
        }
        // Ids are integers we read ourselves, so listing them inline is safe.
        string idList = string.Join(",", ids.ConvertAll(id => id.ToString(CultureInfo.InvariantCulture)));
        BookQuery query = new BookQuery { UserId = userId };

        using (SqliteCommand select = Command(connection, $@"
            SELECT b.id, b.title, b.sort_title, c.public_id, c.width, c.height,
                   NOT EXISTS (SELECT 1 FROM edition e WHERE e.book_id = b.id AND {HasPresentFile}),
                   (SELECT rs.status FROM reading_status rs WHERE rs.user_id = @userId AND rs.book_id = b.id),
                   (SELECT p.total_progression FROM progress p JOIN edition e ON e.id = p.edition_id
                    WHERE p.user_id = @userId AND e.book_id = b.id ORDER BY p.read_at DESC LIMIT 1)
            FROM book b
            LEFT JOIN cover c ON c.id = ({CoverIdOf("b.id")})
            WHERE b.id IN ({idList})", query, null))
        using (SqliteDataReader reader = select.ExecuteReader())
        {
            while (reader.Read())
            {
                BookSummaryData book = new BookSummaryData
                {
                    Id = reader.GetInt64(0),
                    Title = reader.GetString(1),
                    SortTitle = reader.GetString(2),
                    CoverPublicId = reader.IsDBNull(3) ? null : reader.GetString(3),
                    CoverWidth = reader.IsDBNull(4) ? null : reader.GetInt32(4),
                    CoverHeight = reader.IsDBNull(5) ? null : reader.GetInt32(5),
                    Missing = reader.GetBoolean(6),
                    Status = reader.IsDBNull(7) ? ReadingStatus.Unread : ProgressRepository.ParseStatus(reader.GetString(7)),
                    Progress = reader.IsDBNull(8) ? null : reader.GetDouble(8),
                };
                byId[book.Id] = book;
            }
        }

        using (SqliteCommand select = Command(connection, $@"
            SELECT c.book_id, p.name FROM book_contributor c JOIN person p ON p.id = c.person_id
            WHERE c.role = 'aut' AND c.book_id IN ({idList})
            ORDER BY c.book_id, c.ordinal", query, null))
        using (SqliteDataReader reader = select.ExecuteReader())
        {
            while (reader.Read())
            {
                byId[reader.GetInt64(0)].Authors.Add(reader.GetString(1));
            }
        }

        using (SqliteCommand select = Command(connection, $@"
            SELECT bs.book_id, s.name, bs.position, s.id FROM book_series bs JOIN series s ON s.id = bs.series_id
            WHERE bs.book_id IN ({idList})
            ORDER BY bs.book_id, s.sort_name COLLATE NOCASE", query, null))
        using (SqliteDataReader reader = select.ExecuteReader())
        {
            while (reader.Read())
            {
                byId[reader.GetInt64(0)].Series.Add(new SeriesEntryData
                {
                    Name = reader.GetString(1),
                    Position = reader.IsDBNull(2) ? null : reader.GetDouble(2),
                    Id = reader.GetInt64(3),
                });
            }
        }
        return byId;
    }

    // The name of a series in a library the user can see; null for any other id. Books are
    // then found by that name (a series of the same name in another of their libraries is
    // the same series), so a series they can't see must never lend its id or its spelling.
    private static string SeriesName(SqliteConnection connection, long? seriesId, long userId)
    {
        string name = null;
        if (seriesId != null)
        {
            using SqliteCommand select = connection.CreateCommand();
            select.CommandText = "SELECT s.name FROM series s JOIN library l ON l.id = s.library_id WHERE s.id = @id AND " + BookVisibility.VisibleLibraryRow;
            select.Parameters.AddWithValue("@id", seriesId.Value);
            select.Parameters.AddWithValue("@userId", userId);
            name = select.ExecuteScalar() as string;
        }
        return name;
    }

    // Group keys are series names (text) or ids (integers); both go out as text.
    private static string ReadKey(SqliteDataReader reader, int ordinal)
    {
        object value = reader.GetValue(ordinal);
        return value is long number ? number.ToString(CultureInfo.InvariantCulture) : (string)value;
    }

    private static List<long> Ids(List<(long Id, string GroupKey)> rows)
    {
        HashSet<long> seen = new HashSet<long>();
        List<long> ids = new List<long>();
        foreach ((long id, string _) in rows)
        {
            if (seen.Add(id))
            {
                ids.Add(id);
            }
        }
        return ids;
    }

    // A book in two groups is two rows, each with its own group key.
    private static BookSummaryData Copy(BookSummaryData book)
    {
        BookSummaryData copy = new BookSummaryData
        {
            Id = book.Id,
            Title = book.Title,
            SortTitle = book.SortTitle,
            CoverPublicId = book.CoverPublicId,
            CoverWidth = book.CoverWidth,
            CoverHeight = book.CoverHeight,
            Missing = book.Missing,
            Status = book.Status,
            Progress = book.Progress,
        };
        copy.Authors.AddRange(book.Authors);
        copy.Series.AddRange(book.Series);
        return copy;
    }

    internal static SqliteCommand Command(SqliteConnection connection, string sql, BookQuery query, string seriesName)
    {
        SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddWithValue("@userId", query.UserId);
        command.Parameters.AddWithValue("@includeMissing", query.IncludeMissing ? 1 : 0);
        Add(command, "@libraryId", query.LibraryId);
        Add(command, "@authorId", query.AuthorId);
        Add(command, "@seriesName", seriesName);
        Add(command, "@text", string.IsNullOrWhiteSpace(query.Text) ? null : NameFilter.Like(query.Text));
        Add(command, "@folded", string.IsNullOrWhiteSpace(query.Text) ? null : NameFilter.Folded(query.Text));
        Add(command, "@genre", query.Genre);
        Add(command, "@tag", query.Tag);
        return command;
    }

    private static void Add(SqliteCommand command, string name, object value)
    {
        if (command.CommandText.Contains(name))
        {
            command.Parameters.AddWithValue(name, value ?? System.DBNull.Value);
        }
    }
}
