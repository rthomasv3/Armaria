using System;
using System.Collections.Generic;
using System.Text;
using Microsoft.Data.Sqlite;
using Armaria.Server.DataAccess.Abstractions;
using Armaria.Server.DataAccess.Data;

namespace Armaria.Server.DataAccess;

public sealed class ComicRepository : IComicRepository
{
    private const string VisibleBook = BookVisibility.VisibleBook;
    private const string VisibleEdition = BookVisibility.VisibleEdition;

    // When this user last read the book (b), in any edition; null = never.
    private const string LastReadAt = @"(SELECT MAX(p.read_at) FROM progress p JOIN edition e ON e.id = p.edition_id
        WHERE p.user_id = @userId AND e.book_id = b.id)";

    private readonly ConnectionManager _connectionManager;

    public ComicRepository(ConnectionManager connectionManager)
    {
        _connectionManager = connectionManager;
    }

    public ComicSeriesPageData ListSeries(ComicSeriesQuery query)
    {
        ComicSeriesPageData page = new ComicSeriesPageData();
        using SqliteConnection connection = _connectionManager.CreateConnection();
        string direction = query.Descending ? "DESC" : "ASC";
        string order = query.Sort switch
        {
            ComicSeriesSort.Added => $"added {direction}, sort_name COLLATE NOCASE, id",
            ComicSeriesSort.LastRead => $"(last_read IS NULL), last_read {direction}, sort_name COLLATE NOCASE, id",
            _ => $"sort_name COLLATE NOCASE {direction}, id {direction}",
        };
        // The slice's tiles, then each one's first book in reading order (only for those).
        List<long> firstIds = new List<long>();
        int total = 0;
        using (SqliteCommand select = Command(connection, TilesCte(query) + $@"
            SELECT t.id, t.name, t.n, t.done, t.started, t.has_ch, t.has_vol, t.has_issue, t.all_books, t.total,
                   (SELECT b.id FROM book b
                    WHERE b.series_edition_id = t.seid AND (NOT t.numbered OR b.volume_number IS NOT NULL OR b.chapter_number IS NOT NULL)
                      AND {VisibleBook}
                    ORDER BY (b.volume_number IS NULL), b.volume_number, (b.chapter_number IS NULL), b.chapter_number,
                             b.sort_title COLLATE NOCASE, b.id
                    LIMIT 1)
            FROM (SELECT tiles.*, COUNT(*) OVER () AS total, ROW_NUMBER() OVER (ORDER BY {order}) AS pos FROM tiles) t
            WHERE t.pos > @offset AND t.pos <= @offset + @limit
            ORDER BY t.pos", query))
        {
            select.Parameters.AddWithValue("@limit", query.Limit);
            select.Parameters.AddWithValue("@offset", query.Offset);
            using SqliteDataReader reader = select.ExecuteReader();
            while (reader.Read())
            {
                bool chapters = reader.GetBoolean(5);
                bool volumes = reader.GetBoolean(6);
                bool issues = reader.GetBoolean(7);
                int kinds = (chapters ? 1 : 0) + (volumes ? 1 : 0) + (issues ? 1 : 0);
                string unit = kinds != 1 ? "book" : chapters ? "chapter" : volumes ? "volume" : "issue";
                page.Series.Add(new ComicSeriesTileData
                {
                    Id = reader.GetInt64(0),
                    Name = reader.GetString(1),
                    BookCount = reader.GetInt32(2),
                    FinishedCount = reader.GetInt32(3),
                    Started = reader.GetBoolean(4),
                    Unit = unit,
                    AllBooks = reader.GetInt32(8),
                });
                total = reader.GetInt32(9);
                firstIds.Add(reader.GetInt64(10));
            }
        }
        // The total comes with the first slice only, as for books.
        page.Total = query.Offset == 0 ? total : null;

        Dictionary<long, BookSummaryData> summaries = BookRepository.ReadSummaries(connection, firstIds, query.UserId);
        for (int i = 0; i < page.Series.Count; i++)
        {
            page.Series[i].First = summaries[firstIds[i]];
        }
        return page;
    }

    public ComicSeriesDetailsData GetSeries(long seriesId, long userId)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        ComicSeriesDetailsData series = ReadSeriesRow(connection, seriesId);
        if (series != null)
        {
            ReadSeriesBooks(connection, series, userId);
            if (series.Editions.Count == 0)
            {
                series = null;
            }
        }
        if (series != null)
        {
            ReadSeriesAuthors(connection, series, userId);
        }
        return series;
    }

    public List<long> SetReadingDirection(long seriesId, long seriesEditionId, ReadingDirection? direction, long userId)
    {
        List<long> books = null;
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteTransaction transaction = connection.BeginTransaction();
        List<long> visible = new List<long>();
        using (SqliteCommand select = Command(connection, $@"
            SELECT b.id FROM book b
            JOIN series_edition se ON se.id = b.series_edition_id
            JOIN series s ON s.id = se.series_id
            JOIN library l ON l.id = s.library_id
            WHERE se.id = @seriesEditionId AND s.id = @seriesId AND l.type = 'comics' AND {VisibleBook}",
            new ComicSeriesQuery { UserId = userId }))
        {
            select.Transaction = transaction;
            select.Parameters.AddWithValue("@seriesEditionId", seriesEditionId);
            select.Parameters.AddWithValue("@seriesId", seriesId);
            using SqliteDataReader reader = select.ExecuteReader();
            while (reader.Read())
            {
                visible.Add(reader.GetInt64(0));
            }
        }
        if (visible.Count > 0)
        {
            ImportRepository.Execute(connection, transaction, "UPDATE series_edition SET reading_direction = @direction WHERE id = @id",
                ("@direction", ImportRepository.ReadingDirectionToDbValue(direction)), ("@id", seriesEditionId));
            transaction.Commit();
            books = visible;
        }
        return books;
    }

    // The book page's place for a comic: null for a book that isn't in a series edition.
    internal static ComicPlaceData ReadPlace(SqliteConnection connection, long bookId, long userId)
    {
        ComicPlaceData place = null;
        using (SqliteCommand select = connection.CreateCommand())
        {
            select.CommandText = @"
                SELECT s.id, s.name, se.id, se.name, se.reading_direction, b.volume_number, b.volume_kind, b.chapter_number, b.reading_direction
                FROM book b JOIN series_edition se ON se.id = b.series_edition_id JOIN series s ON s.id = se.series_id
                WHERE b.id = @bookId";
            select.Parameters.AddWithValue("@bookId", bookId);
            using SqliteDataReader reader = select.ExecuteReader();
            if (reader.Read())
            {
                place = new ComicPlaceData
                {
                    SeriesId = reader.GetInt64(0),
                    SeriesName = reader.GetString(1),
                    SeriesEditionId = reader.GetInt64(2),
                    SeriesEditionName = reader.GetString(3),
                    SeriesEditionReadingDirection = ImportRepository.ReadingDirectionFromDbValue(Text(reader, 4)),
                    VolumeNumber = Number(reader, 5),
                    VolumeKind = ImportRepository.VolumeKindFromDbValue(Text(reader, 6)),
                    ChapterNumber = Number(reader, 7),
                    ReadingDirection = ImportRepository.ReadingDirectionFromDbValue(Text(reader, 8)),
                };
            }
        }

        if (place != null)
        {
            using SqliteCommand count = Command(connection, $@"
                SELECT COUNT(*) FROM book b JOIN series_edition se ON se.id = b.series_edition_id
                WHERE se.series_id = @seriesId AND (b.id = @bookId OR {VisibleBook})", new ComicSeriesQuery { UserId = userId });
            count.Parameters.AddWithValue("@seriesId", place.SeriesId);
            count.Parameters.AddWithValue("@bookId", bookId);
            place.SeriesBookCount = (int)(long)count.ExecuteScalar();
        }

        if (place != null && (place.VolumeNumber != null || place.ChapterNumber != null))
        {
            List<ComicNeighbourData> siblings = new List<ComicNeighbourData>();
            using SqliteCommand select = Command(connection, $@"
                SELECT b.id, b.volume_number, b.volume_kind, b.chapter_number FROM book b
                WHERE b.series_edition_id = @seriesEditionId AND (b.volume_number IS NOT NULL OR b.chapter_number IS NOT NULL)
                  AND (b.id = @bookId OR {VisibleBook})", new ComicSeriesQuery { UserId = userId });
            select.Parameters.AddWithValue("@seriesEditionId", place.SeriesEditionId);
            select.Parameters.AddWithValue("@bookId", bookId);
            using (SqliteDataReader reader = select.ExecuteReader())
            {
                while (reader.Read())
                {
                    siblings.Add(new ComicNeighbourData
                    {
                        Id = reader.GetInt64(0),
                        VolumeNumber = Number(reader, 1),
                        VolumeKind = ImportRepository.VolumeKindFromDbValue(Text(reader, 2)),
                        ChapterNumber = Number(reader, 3),
                    });
                }
            }
            siblings.Sort((a, b) => CompareReadingOrder(a.VolumeNumber, a.ChapterNumber, a.Id, b.VolumeNumber, b.ChapterNumber, b.Id));
            int index = siblings.FindIndex(s => s.Id == bookId);
            place.Previous = index > 0 ? siblings[index - 1] : null;
            place.Next = index >= 0 && index < siblings.Count - 1 ? siblings[index + 1] : null;
        }
        return place;
    }

    // Reading order within a series edition: volumes in order, a volume's chapters after
    // it, chapters with no volume after every volume; then Specials (both numbers null).
    public static int CompareReadingOrder(double? volumeA, double? chapterA, long idA, double? volumeB, double? chapterB, long idB)
    {
        int result = (volumeA == null).CompareTo(volumeB == null);
        if (result == 0 && volumeA != null)
        {
            result = volumeA.Value.CompareTo(volumeB.Value);
        }
        if (result == 0)
        {
            result = (chapterA == null).CompareTo(chapterB == null);
        }
        if (result == 0 && chapterA != null)
        {
            result = chapterA.Value.CompareTo(chapterB.Value);
        }
        return result != 0 ? result : idA.CompareTo(idB);
    }

    // One grouped pass over the library's visible comic books, per series edition (ed): its
    // counts for every book and for its numbered ones, the kinds of number, and the newest
    // added / last read. Then per series (pick) the counted series edition (Standard, else
    // the first) and the series' totals; tiles is one row per series after the filters,
    // counting the counted edition's numbered books (or every book, when none is). The
    // filters are uncorrelated IN lists, worked out once.
    private static string TilesCte(ComicSeriesQuery query)
    {
        bool lastRead = query.Sort == ComicSeriesSort.LastRead;
        const string InLibrary = "FROM book b JOIN series_edition x ON x.id = b.series_edition_id";
        StringBuilder filter = new StringBuilder("1");
        if (!string.IsNullOrWhiteSpace(query.Text))
        {
            filter.Append($@" AND (s.name LIKE @text ESCAPE '\'
                OR s.id IN (SELECT x.series_id {InLibrary} JOIN book_contributor bc ON bc.book_id = b.id AND bc.role = 'aut'
                            JOIN person p ON p.id = bc.person_id
                            WHERE +b.library_id = @libraryId AND p.name LIKE @text ESCAPE '\' AND {VisibleBook}))");
        }
        if (!string.IsNullOrWhiteSpace(query.Genre))
        {
            filter.Append($@" AND s.id IN (SELECT x.series_id {InLibrary} JOIN book_genre bg ON bg.book_id = b.id JOIN genre g ON g.id = bg.genre_id
                WHERE +b.library_id = @libraryId AND g.name = @genre AND {VisibleBook})");
        }
        if (!string.IsNullOrWhiteSpace(query.Tag))
        {
            filter.Append($@" AND s.id IN (SELECT x.series_id {InLibrary} JOIN book_tag bt ON bt.book_id = b.id JOIN tag t ON t.id = bt.tag_id
                WHERE +b.library_id = @libraryId AND t.name = @tag AND {VisibleBook})");
        }
        return $@"
            WITH ed AS (
                SELECT seid, COUNT(*) AS all_n, SUM(num) AS num_n,
                       SUM(st IS 'finished') AS all_done, SUM(num AND st IS 'finished') AS num_done,
                       MAX(st IS 'finished' OR st IS 'in_progress') AS all_started,
                       MAX(num AND (st IS 'finished' OR st IS 'in_progress')) AS num_started,
                       MAX(c IS NOT NULL) AS has_ch, MAX(c IS NULL AND k IS 'volume') AS has_vol, MAX(c IS NULL AND k IS 'issue') AS has_issue,
                       MAX(added) AS added, MAX(last_read) AS last_read
                FROM (
                    SELECT b.series_edition_id AS seid, (b.volume_number IS NOT NULL OR b.chapter_number IS NOT NULL) AS num,
                           b.volume_kind AS k, b.chapter_number AS c, b.created_at AS added,
                           rs.status AS st,
                           {(lastRead ? LastReadAt : "NULL")} AS last_read
                    FROM book b
                    -- A join, not a subquery: SQLite would copy a subquery into every aggregate.
                    LEFT JOIN reading_status rs ON rs.user_id = @userId AND rs.book_id = b.id
                    WHERE +b.library_id = @libraryId AND b.series_edition_id IS NOT NULL AND {VisibleBook}
                )
                GROUP BY seid
            ),
            pick AS (
                SELECT se.series_id AS sid, ed.*,
                       ROW_NUMBER() OVER (PARTITION BY se.series_id ORDER BY (se.name = 'Standard' COLLATE NOCASE) DESC, se.id) AS pr,
                       SUM(ed.all_n) OVER (PARTITION BY se.series_id) AS series_books,
                       MAX(ed.added) OVER (PARTITION BY se.series_id) AS series_added,
                       MAX(ed.last_read) OVER (PARTITION BY se.series_id) AS series_read
                FROM ed JOIN series_edition se ON se.id = ed.seid
            ),
            tiles AS (
                SELECT s.id, s.name, s.sort_name, p.seid, p.num_n > 0 AS numbered,
                       p.series_books AS all_books, p.series_added AS added, p.series_read AS last_read,
                       CASE WHEN p.num_n > 0 THEN p.num_n ELSE p.all_n END AS n,
                       CASE WHEN p.num_n > 0 THEN p.num_done ELSE p.all_done END AS done,
                       CASE WHEN p.num_n > 0 THEN p.num_started ELSE p.all_started END AS started,
                       p.has_ch, p.has_vol, p.has_issue
                FROM pick p JOIN series s ON s.id = p.sid
                WHERE p.pr = 1 AND {filter}
            )";
    }

    private static ComicSeriesDetailsData ReadSeriesRow(SqliteConnection connection, long seriesId)
    {
        ComicSeriesDetailsData series = null;
        using SqliteCommand select = connection.CreateCommand();
        select.CommandText = @"SELECT s.id, s.name, s.library_id FROM series s JOIN library l ON l.id = s.library_id
            WHERE s.id = @id AND l.type = 'comics'";
        select.Parameters.AddWithValue("@id", seriesId);
        using SqliteDataReader reader = select.ExecuteReader();
        if (reader.Read())
        {
            series = new ComicSeriesDetailsData { Id = reader.GetInt64(0), Name = reader.GetString(1), LibraryId = reader.GetInt64(2) };
        }
        return series;
    }

    private static void ReadSeriesBooks(SqliteConnection connection, ComicSeriesDetailsData series, long userId)
    {
        Dictionary<long, ComicSeriesEditionData> editions = new Dictionary<long, ComicSeriesEditionData>();
        List<(long EditionId, ComicBookData Book, long Id)> rows = new List<(long, ComicBookData, long)>();
        using (SqliteCommand select = Command(connection, $@"
            SELECT b.id, se.id, se.name, se.reading_direction, b.volume_number, b.volume_kind, b.chapter_number,
                   (SELECT e.page_count FROM edition e WHERE e.book_id = b.id AND {VisibleEdition} ORDER BY e.id LIMIT 1),
                   {LastReadAt}
            FROM book b JOIN series_edition se ON se.id = b.series_edition_id
            WHERE se.series_id = @seriesId AND {VisibleBook}", new ComicSeriesQuery { UserId = userId }))
        {
            select.Parameters.AddWithValue("@seriesId", series.Id);
            using SqliteDataReader reader = select.ExecuteReader();
            while (reader.Read())
            {
                long editionId = reader.GetInt64(1);
                if (!editions.ContainsKey(editionId))
                {
                    editions[editionId] = new ComicSeriesEditionData
                    {
                        Id = editionId,
                        Name = reader.GetString(2),
                        ReadingDirection = ImportRepository.ReadingDirectionFromDbValue(Text(reader, 3)),
                    };
                }
                rows.Add((editionId, new ComicBookData
                {
                    VolumeNumber = Number(reader, 4),
                    VolumeKind = ImportRepository.VolumeKindFromDbValue(Text(reader, 5)),
                    ChapterNumber = Number(reader, 6),
                    PageCount = reader.IsDBNull(7) ? null : reader.GetInt32(7),
                    LastReadAt = reader.IsDBNull(8) ? null : reader.GetInt64(8),
                }, reader.GetInt64(0)));
            }
        }

        Dictionary<long, BookSummaryData> summaries = BookRepository.ReadSummaries(connection, rows.ConvertAll(r => r.Id), userId);
        foreach ((long editionId, ComicBookData book, long id) in rows)
        {
            book.Book = summaries[id];
            editions[editionId].Books.Add(book);
        }
        foreach (ComicSeriesEditionData edition in editions.Values)
        {
            edition.Books.Sort((a, b) =>
            {
                bool specialA = a.VolumeNumber == null && a.ChapterNumber == null;
                bool specialB = b.VolumeNumber == null && b.ChapterNumber == null;
                int result = specialA && specialB
                    ? string.Compare(a.Book.SortTitle, b.Book.SortTitle, StringComparison.OrdinalIgnoreCase)
                    : 0;
                return result != 0 ? result : CompareReadingOrder(a.VolumeNumber, a.ChapterNumber, a.Book.Id, b.VolumeNumber, b.ChapterNumber, b.Book.Id);
            });
            series.Editions.Add(edition);
        }
        // Standard first, then by name.
        series.Editions.Sort((a, b) =>
        {
            bool standardA = string.Equals(a.Name, "Standard", StringComparison.OrdinalIgnoreCase);
            bool standardB = string.Equals(b.Name, "Standard", StringComparison.OrdinalIgnoreCase);
            return standardA != standardB ? (standardA ? -1 : 1) : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
        });
    }

    private static void ReadSeriesAuthors(SqliteConnection connection, ComicSeriesDetailsData series, long userId)
    {
        using SqliteCommand select = Command(connection, $@"
            SELECT p.id, p.name, COUNT(*) AS books FROM book b
            JOIN series_edition se ON se.id = b.series_edition_id
            JOIN book_contributor c ON c.book_id = b.id AND c.role = 'aut'
            JOIN person p ON p.id = c.person_id
            WHERE se.series_id = @seriesId AND {VisibleBook}
            GROUP BY p.id
            ORDER BY books DESC, p.sort_name COLLATE NOCASE", new ComicSeriesQuery { UserId = userId });
        select.Parameters.AddWithValue("@seriesId", series.Id);
        using SqliteDataReader reader = select.ExecuteReader();
        while (reader.Read())
        {
            series.Authors.Add(new PersonRefData { Id = reader.GetInt64(0), Name = reader.GetString(1) });
        }
    }

    private static SqliteCommand Command(SqliteConnection connection, string sql, ComicSeriesQuery query)
    {
        SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddWithValue("@userId", query.UserId);
        command.Parameters.AddWithValue("@includeMissing", 0);
        Add(command, "@libraryId", query.LibraryId);
        Add(command, "@text", string.IsNullOrWhiteSpace(query.Text) ? null : "%" + BookRepository.EscapeLike(query.Text.Trim()) + "%");
        Add(command, "@genre", query.Genre);
        Add(command, "@tag", query.Tag);
        return command;
    }

    private static void Add(SqliteCommand command, string name, object value)
    {
        if (command.CommandText.Contains(name))
        {
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }
    }

    private static string Text(SqliteDataReader reader, int ordinal)
    {
        return reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);
    }

    private static double? Number(SqliteDataReader reader, int ordinal)
    {
        return reader.IsDBNull(ordinal) ? null : reader.GetDouble(ordinal);
    }
}
