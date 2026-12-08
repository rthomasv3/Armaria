using System.Collections.Generic;
using System.Globalization;
using Microsoft.Data.Sqlite;
using Armaria.Server.DataAccess.Abstractions;
using Armaria.Server.DataAccess.Data;

namespace Armaria.Server.DataAccess;

public sealed class SearchRepository : ISearchRepository
{
    private readonly ConnectionManager _connectionManager;

    public SearchRepository(ConnectionManager connectionManager)
    {
        _connectionManager = connectionManager;
    }

    public List<SearchableBookData> ReadBooks()
    {
        List<SearchableBookData> books = new List<SearchableBookData>();
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteCommand select = connection.CreateCommand();
        select.CommandText = "SELECT id, title, subtitle, sort_title FROM book";
        using SqliteDataReader reader = select.ExecuteReader();
        while (reader.Read())
        {
            books.Add(new SearchableBookData
            {
                Id = reader.GetInt64(0),
                Title = reader.GetString(1),
                Subtitle = reader.IsDBNull(2) ? null : reader.GetString(2),
                SortTitle = reader.GetString(3),
            });
        }
        return books;
    }

    public SearchNamesData ReadNames()
    {
        SearchNamesData names = new SearchNamesData();
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteCommand select = connection.CreateCommand();
        select.CommandText = "SELECT 0, id, name, sort_name FROM person UNION ALL SELECT 1, id, name, sort_name FROM series";
        using SqliteDataReader reader = select.ExecuteReader();
        while (reader.Read())
        {
            SearchableNameData name = new SearchableNameData { Name = reader.GetString(2), SortName = reader.GetString(3) };
            (reader.GetInt32(0) == 0 ? names.People : names.Series)[reader.GetInt64(1)] = name;
        }
        return names;
    }

    public List<SearchLinkData> ReadLinks(SearchLinkKind kind, List<long> ids)
    {
        List<SearchLinkData> links = new List<SearchLinkData>();
        if (ids.Count == 0)
        {
            return links;
        }
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteCommand select = connection.CreateCommand();
        // Through each link table's index on the linked id.
        select.CommandText = kind == SearchLinkKind.Author
            ? $"SELECT book_id, person_id FROM book_contributor WHERE person_id IN ({IdList(ids)}) AND role = 'aut'"
            // Comics belong to their series through their series edition, never book_series.
            : $@"SELECT book_id, series_id FROM book_series WHERE series_id IN ({IdList(ids)})
                UNION ALL
                SELECT b.id, se.series_id FROM series_edition se JOIN book b ON b.series_edition_id = se.id
                WHERE se.series_id IN ({IdList(ids)})";
        using SqliteDataReader reader = select.ExecuteReader();
        while (reader.Read())
        {
            links.Add(new SearchLinkData(reader.GetInt64(0), reader.GetInt64(1)));
        }
        return links;
    }

    public List<SearchLinkData> ReadAuthorsOf(List<long> bookIds)
    {
        List<SearchLinkData> links = new List<SearchLinkData>();
        if (bookIds.Count == 0)
        {
            return links;
        }
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteCommand select = connection.CreateCommand();
        select.CommandText = $"SELECT book_id, person_id FROM book_contributor WHERE role = 'aut' AND book_id IN ({IdList(bookIds)})";
        using SqliteDataReader reader = select.ExecuteReader();
        while (reader.Read())
        {
            links.Add(new SearchLinkData(reader.GetInt64(0), reader.GetInt64(1)));
        }
        return links;
    }

    // Past this many books, one pass over every book is cheaper than listing them
    // (measured on the 50k test library: 20,000 listed ~16 ms, a full pass ~24 ms).
    private const int MaxListedIds = 20_000;

    public HashSet<long> VisibleBooks(ICollection<long> bookIds, long userId)
    {
        HashSet<long> visible = new HashSet<long>();
        if (bookIds.Count == 0)
        {
            return visible;
        }
        bool listed = bookIds.Count <= MaxListedIds;
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteCommand select = connection.CreateCommand();
        select.CommandText = listed
            ? $"SELECT b.id FROM book b WHERE b.id IN ({IdList(new List<long>(bookIds))}) AND {BookVisibility.VisibleBook}"
            : $"SELECT b.id FROM book b WHERE {BookVisibility.VisibleBook}";
        select.Parameters.AddWithValue("@userId", userId);
        select.Parameters.AddWithValue("@includeMissing", 0);
        using SqliteDataReader reader = select.ExecuteReader();
        while (reader.Read())
        {
            visible.Add(reader.GetInt64(0));
        }
        if (!listed)
        {
            visible.IntersectWith(bookIds);
        }
        return visible;
    }

    // Ids are integers the server read itself, so listing them inline is safe.
    private static string IdList(List<long> ids)
    {
        return string.Join(",", ids.ConvertAll(id => id.ToString(CultureInfo.InvariantCulture)));
    }
}
