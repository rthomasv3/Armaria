using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Armaria.Server.DataAccess;
using Armaria.Server.DataAccess.Abstractions;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Formats;
using Armaria.Server.Live;
using Armaria.Server.Services.Abstractions;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Services;

// Validates and normalizes metadata edits, then saves them through the one write path
// (IMetadataRepository). The import's rules apply: names matched ignoring case, genres
// through the alias list, computed sort titles and sort names for anything new.
public sealed partial class MetadataService : IMetadataService
{
    public const int MaxTitle = 500;
    public const int MaxName = 200;
    public const int MaxDescription = 100_000;
    public const int MaxLanguage = 35;
    public const int MaxPageCount = 100_000;

    private readonly IMetadataRepository _metadata;
    private readonly IImportRepository _imports;
    private readonly ILookupQueue _lookups;
    private readonly TimeProvider _time;
    private readonly ILiveHints _hints;

    public MetadataService(IMetadataRepository metadata, IImportRepository imports, ILookupQueue lookups, TimeProvider time,
        ILiveHints hints)
    {
        _hints = hints;
        _metadata = metadata;
        _imports = imports;
        _lookups = lookups;
        _time = time;
    }

    public BookDetailsData GetBook(long bookId, UserData user)
    {
        return _metadata.GetVisible(bookId, user.Id);
    }

    public MetadataResult UpdateBook(long bookId, UserData user, BookEdit edit)
    {
        MetadataResult result = new MetadataResult { Status = MetadataStatus.NotFound };
        if (_metadata.GetVisible(bookId, user.Id) != null)
        {
            BookMetadataData metadata = new BookMetadataData();
            result.Status = ValidateBook(edit, metadata);
            if (result.Status == MetadataStatus.Success)
            {
                result.Status = _metadata.UpdateBook(bookId, metadata, Now()) ? MetadataStatus.Success : MetadataStatus.NotFound;
            }
        }
        if (result.Status == MetadataStatus.Success)
        {
            result.Book = _metadata.GetVisible(bookId, user.Id);
            _hints.BooksUpdated(bookId);
        }
        return result;
    }

    public MetadataResult UpdateEdition(long bookId, long editionId, UserData user, EditionEdit edit)
    {
        MetadataResult result = new MetadataResult { Status = MetadataStatus.NotFound };
        BookDetailsData book = _metadata.GetVisible(bookId, user.Id);
        EditionDetailsData current = book?.Editions.Find(e => e.Edition.Id == editionId);
        if (current != null)
        {
            EditionMetadataData metadata = new EditionMetadataData();
            result.Status = ValidateEdition(edit, metadata);
            if (result.Status == MetadataStatus.Success)
            {
                // A new ISBN (fixed, added or cleared) starts the automatic lookup over.
                if (metadata.Isbn != current.Edition.Isbn)
                {
                    metadata.NewLookupState = metadata.Isbn == null ? LookupState.NoIsbn : LookupState.Pending;
                }
                result.Status = _metadata.UpdateEdition(editionId, metadata, Now()) ? MetadataStatus.Success : MetadataStatus.NotFound;
                if (result.Status == MetadataStatus.Success && metadata.NewLookupState == LookupState.Pending)
                {
                    _lookups.Wake();
                }
            }
        }
        if (result.Status == MetadataStatus.Success)
        {
            result.Book = _metadata.GetVisible(bookId, user.Id);
            _hints.BooksUpdated(bookId);
        }
        return result;
    }

    public MetadataResult SaveMatch(long bookId, long editionId, UserData user, BookEdit book, EditionEdit edition, string openLibraryKey,
        CoverData cover)
    {
        MetadataResult result = new MetadataResult { Status = MetadataStatus.NotFound };
        BookDetailsData current = _metadata.GetVisible(bookId, user.Id);
        if (current != null && current.Editions.Exists(e => e.Edition.Id == editionId))
        {
            BookMetadataData bookData = new BookMetadataData();
            EditionMetadataData editionData = new EditionMetadataData();
            result.Status = ValidateBook(book, bookData);
            if (result.Status == MetadataStatus.Success)
            {
                result.Status = ValidateEdition(edition, editionData);
            }
            if (result.Status == MetadataStatus.Success)
            {
                bool saved = _metadata.SaveMatch(bookId, bookData, editionId, editionData, openLibraryKey, cover, Now());
                result.Status = saved ? MetadataStatus.Success : MetadataStatus.NotFound;
            }
        }
        if (result.Status == MetadataStatus.Success)
        {
            result.Book = _metadata.GetVisible(bookId, user.Id);
            _hints.BooksUpdated(bookId);
        }
        return result;
    }

    public const double MaxComicNumber = 100_000;

    private static MetadataStatus ValidateComic(ComicEdit edit, BookMetadataData metadata)
    {
        MetadataStatus status = MetadataStatus.Success;
        ReadingDirection? direction = ImportRepository.ReadingDirectionFromDbValue(edit.ReadingDirection);
        if (!ValidNumber(edit.VolumeNumber) || !ValidNumber(edit.ChapterNumber))
        {
            status = MetadataStatus.InvalidNumber;
        }
        else if (edit.ReadingDirection != null && direction == null)
        {
            status = MetadataStatus.InvalidDirection;
        }
        else
        {
            metadata.Comic = new ComicMetadataData { VolumeNumber = edit.VolumeNumber, ChapterNumber = edit.ChapterNumber, ReadingDirection = direction };
        }
        return status;
    }

    private static bool ValidNumber(double? number)
    {
        return number == null || (double.IsFinite(number.Value) && number.Value >= 0 && number.Value <= MaxComicNumber);
    }

    private MetadataStatus ValidateBook(BookEdit edit, BookMetadataData metadata)
    {
        MetadataStatus status = MetadataStatus.Success;
        metadata.Title = Clean(edit.Title);
        metadata.Subtitle = Clean(edit.Subtitle);
        metadata.Description = CleanDescription(edit.Description);
        string sortTitle = Clean(edit.SortTitle);

        if (metadata.Title == null || metadata.Title.Length > MaxTitle)
        {
            status = MetadataStatus.InvalidTitle;
        }
        else if (TooLong(metadata.Subtitle, MaxTitle) || TooLong(sortTitle, MaxTitle) || TooLong(metadata.Description, MaxDescription))
        {
            status = MetadataStatus.TextTooLong;
        }
        else
        {
            metadata.SortTitle = MetadataRules.SortTitle(metadata.Title, sortTitle);
            status = AddContributors(edit.Contributors, metadata);
        }

        if (status == MetadataStatus.Success)
        {
            status = AddSeries(edit.Series, metadata);
        }
        if (status == MetadataStatus.Success)
        {
            List<string> existingGenres = edit.Genres == null || edit.Genres.Count == 0 ? new List<string>() : _imports.GetGenreNames();
            status = AddNames(edit.Genres, metadata.Genres, name => GenreList.Match(name, existingGenres) ?? name);
        }
        if (status == MetadataStatus.Success)
        {
            status = AddNames(edit.Tags, metadata.Tags, name => name);
        }
        if (status == MetadataStatus.Success && edit.Comic != null)
        {
            status = ValidateComic(edit.Comic, metadata);
        }
        return status;
    }

    private static MetadataStatus AddContributors(List<ContributorEdit> contributors, BookMetadataData metadata)
    {
        MetadataStatus status = MetadataStatus.Success;
        foreach (ContributorEdit contributor in contributors ?? new List<ContributorEdit>())
        {
            string name = Clean(contributor?.Name);
            string role = Clean(contributor?.Role)?.ToLowerInvariant() ?? "aut";
            if (name == null || name.Length > MaxName)
            {
                status = MetadataStatus.InvalidName;
                break;
            }
            if (!RelatorCode().IsMatch(role))
            {
                status = MetadataStatus.InvalidRole;
                break;
            }
            bool duplicate = metadata.Contributors.Exists(c => c.Role == role && string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase));
            if (!duplicate)
            {
                metadata.Contributors.Add(new ContributorData { Name = name, SortName = MetadataRules.AuthorSortName(name, name, null), Role = role });
            }
        }
        return status;
    }

    private static MetadataStatus AddSeries(List<SeriesEdit> series, BookMetadataData metadata)
    {
        MetadataStatus status = MetadataStatus.Success;
        foreach (SeriesEdit entry in series ?? new List<SeriesEdit>())
        {
            string name = Clean(entry?.Name);
            if (name == null || name.Length > MaxName)
            {
                status = MetadataStatus.InvalidName;
                break;
            }
            if (entry.Position != null && (!double.IsFinite(entry.Position.Value) || entry.Position.Value < 0))
            {
                status = MetadataStatus.InvalidPosition;
                break;
            }
            if (!metadata.Series.Exists(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)))
            {
                metadata.Series.Add(new SeriesEntryData { Name = name, SortName = MetadataRules.SortTitle(name, null), Position = entry.Position });
            }
        }
        return status;
    }

    private static MetadataStatus AddNames(List<string> names, List<string> into, Func<string, string> canonical)
    {
        MetadataStatus status = MetadataStatus.Success;
        foreach (string raw in names ?? new List<string>())
        {
            string name = Clean(raw);
            if (name == null || name.Length > MaxName)
            {
                status = MetadataStatus.InvalidName;
                break;
            }
            string value = canonical(name);
            if (!into.Exists(existing => string.Equals(existing, value, StringComparison.OrdinalIgnoreCase)))
            {
                into.Add(value);
            }
        }
        return status;
    }

    private static MetadataStatus ValidateEdition(EditionEdit edit, EditionMetadataData metadata)
    {
        MetadataStatus status = MetadataStatus.Success;
        metadata.Publisher = Clean(edit.Publisher);
        metadata.Language = Clean(edit.Language);
        metadata.PublishedYear = edit.PublishedYear;
        metadata.PageCount = edit.PageCount;
        string isbn = Clean(edit.Isbn);
        metadata.Isbn = isbn == null ? null : MetadataText.NormalizeIsbn(isbn);

        if (TooLong(metadata.Publisher, MaxName) || TooLong(metadata.Language, MaxLanguage))
        {
            status = MetadataStatus.TextTooLong;
        }
        else if (edit.PublishedYear != null && (edit.PublishedYear < 1000 || edit.PublishedYear > 2999))
        {
            status = MetadataStatus.InvalidYear;
        }
        else if (edit.PageCount != null && (edit.PageCount < 1 || edit.PageCount > MaxPageCount))
        {
            status = MetadataStatus.InvalidPageCount;
        }
        else if (isbn != null && metadata.Isbn == null)
        {
            status = MetadataStatus.InvalidIsbn;
        }
        return status;
    }

    private static string Clean(string value)
    {
        string trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }

    // Kept as typed apart from line endings and outer whitespace: paragraphs are separated
    // by a blank line, like imported descriptions.
    private static string CleanDescription(string value)
    {
        return Clean(value?.Replace("\r\n", "\n"));
    }

    private static bool TooLong(string value, int max)
    {
        return value != null && value.Length > max;
    }

    private long Now()
    {
        return _time.GetUtcNow().ToUnixTimeMilliseconds();
    }

    [GeneratedRegex("^[a-z]{3}$")]
    private static partial Regex RelatorCode();
}
