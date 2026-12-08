using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Armaria.Server.DataAccess.Abstractions;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Formats;
using Armaria.Server.Logging.Abstractions;
using Armaria.Server.Metadata.Abstractions;
using Armaria.Server.Metadata.Models;
using Armaria.Server.Metadata.OpenLibrary;
using Armaria.Server.Services.Abstractions;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Services;

public sealed class IdentifyService : IIdentifyService
{
    private readonly IMetadataSource _source;
    private readonly IMetadataService _metadata;
    private readonly IImportRepository _imports;
    private readonly ICoverService _covers;
    private readonly ICoverQueue _coverQueue;
    private readonly ILogService _log;

    public IdentifyService(IMetadataSource source, IMetadataService metadata, IImportRepository imports, ICoverService covers,
        ICoverQueue coverQueue, ILogService log)
    {
        _source = source;
        _metadata = metadata;
        _imports = imports;
        _covers = covers;
        _coverQueue = coverQueue;
        _log = log;
    }

    public async Task<IdentifyResult> Search(long bookId, UserData user, string title, string author, string isbn, CancellationToken token)
    {
        IdentifyResult result = new IdentifyResult { Status = IdentifyStatus.NotFound };
        if (_metadata.GetBook(bookId, user) != null)
        {
            string cleanIsbn = Clean(isbn);
            string normalizedIsbn = cleanIsbn == null ? null : MetadataText.NormalizeIsbn(cleanIsbn);
            string cleanTitle = Clean(title);
            string cleanAuthor = Clean(author);
            bool valid = cleanIsbn != null
                ? normalizedIsbn != null
                : cleanTitle != null && cleanTitle.Length <= MetadataService.MaxTitle && (cleanAuthor == null || cleanAuthor.Length <= MetadataService.MaxName);
            if (!valid)
            {
                result.Status = IdentifyStatus.InvalidSearch;
            }
            else
            {
                CandidateSearchResult found = await _source.Search(cleanTitle, cleanAuthor, normalizedIsbn, token);
                result.Status = found.Failed ? IdentifyStatus.SourceUnavailable : IdentifyStatus.Success;
                result.Candidates.AddRange(found.Candidates);
            }
        }
        return result;
    }

    public async Task<IdentifyResult> Identify(long bookId, long? editionId, UserData user, string editionKey, bool replaceCover, CancellationToken token)
    {
        IdentifyResult result = new IdentifyResult();
        (BookDetailsData book, EditionDetailsData edition) = Find(bookId, editionId, user, result);
        string key = _source.NormalizeKey(editionKey);
        if (result.Status == IdentifyStatus.Success && key == null)
        {
            result.Status = IdentifyStatus.InvalidKey;
        }
        if (result.Status == IdentifyStatus.Success)
        {
            RecordLookupResult record = await _source.GetRecord(key, token);
            await ApplyRecord(book, edition, record, replaceCover, user, result, token);
        }
        return result;
    }

    public async Task<IdentifyResult> Refresh(long bookId, long? editionId, UserData user, bool replaceCover, CancellationToken token)
    {
        IdentifyResult result = new IdentifyResult();
        (BookDetailsData book, EditionDetailsData edition) = Find(bookId, editionId, user, result);
        if (result.Status == IdentifyStatus.Success)
        {
            RecordLookupResult record = null;
            string key = _source.NormalizeKey(edition.Edition.OpenLibraryKey);
            string isbn = MetadataText.NormalizeIsbn(edition.Edition.Isbn);
            if (key != null)
            {
                record = await _source.GetRecord(key, token);
            }
            else if (isbn != null)
            {
                IsbnLookupResult lookup = await _source.LookUpIsbns(new[] { isbn }, token);
                record = new RecordLookupResult { Failed = lookup.Failed.Contains(isbn), Match = lookup.Matches.GetValueOrDefault(isbn) };
            }
            else
            {
                result.Status = IdentifyStatus.NothingToRefresh;
            }

            if (record != null)
            {
                await ApplyRecord(book, edition, record, replaceCover, user, result, token);
            }
        }
        return result;
    }

    // The book and the edition to apply to: the one named, or the only one the user can see.
    private (BookDetailsData, EditionDetailsData) Find(long bookId, long? editionId, UserData user, IdentifyResult result)
    {
        BookDetailsData book = _metadata.GetBook(bookId, user);
        EditionDetailsData edition = null;
        if (book == null)
        {
            result.Status = IdentifyStatus.NotFound;
        }
        else if (editionId != null)
        {
            edition = book.Editions.Find(e => e.Edition.Id == editionId.Value);
            result.Status = edition == null ? IdentifyStatus.NotFound : IdentifyStatus.Success;
        }
        else if (book.Editions.Count == 1)
        {
            edition = book.Editions[0];
            result.Status = IdentifyStatus.Success;
        }
        else
        {
            result.Status = IdentifyStatus.EditionRequired;
        }
        return (book, edition);
    }

    private async Task ApplyRecord(BookDetailsData book, EditionDetailsData edition, RecordLookupResult record, bool replaceCover,
        UserData user, IdentifyResult result, CancellationToken token)
    {
        if (record.Failed)
        {
            result.Status = IdentifyStatus.SourceUnavailable;
        }
        else if (record.Match == null)
        {
            result.Status = IdentifyStatus.NotAtSource;
        }
        else
        {
            MetadataMatch match = record.Match;
            CoverData cover = null;
            bool wantCover = replaceCover || edition.Edition.CoverId == null;
            if (wantCover && match.CoverUrl != null)
            {
                // Downloaded first, so a failure changes nothing.
                CoverDownload download = await _source.DownloadCover(match.CoverUrl, token);
                if (download.Failed)
                {
                    result.Status = IdentifyStatus.SourceUnavailable;
                }
                else if (download.Bytes != null)
                {
                    cover = StoreCover(download.Bytes, edition.Edition.Id);
                }
            }

            if (result.Status == IdentifyStatus.Success)
            {
                MetadataResult saved = _metadata.SaveMatch(book.Id, edition.Edition.Id, user, BuildBookEdit(book, match),
                    BuildEditionEdit(edition.Edition, match), match.EditionKey, cover);
                result.Status = saved.Status == MetadataStatus.Success ? IdentifyStatus.Success
                    : saved.Status == MetadataStatus.NotFound ? IdentifyStatus.NotFound
                    : IdentifyStatus.InvalidMetadata;
                result.MetadataStatus = saved.Status;
                result.Book = saved.Book;
                if (saved.Status == MetadataStatus.Success && cover != null)
                {
                    _coverQueue.Enqueue(cover);
                }
                _log.Info($"Book {book.Id} (edition {edition.Edition.Id}) set from Open Library {match.EditionKey}"
                    + (cover == null ? "" : ", with its cover") + (result.Status == IdentifyStatus.Success ? "" : $"; not saved: {saved.Status}"));
            }
        }
    }

    // Replaced wherever the source has a value; authors, series and tags only filled when
    // the book has none. Values the source has that wouldn't pass validation (too long)
    // count as missing.
    private BookEdit BuildBookEdit(BookDetailsData book, MetadataMatch match)
    {
        string title = Fits(match.Title, MetadataService.MaxTitle);
        BookEdit edit = new BookEdit
        {
            Title = title ?? book.Title,
            SortTitle = title == null ? book.SortTitle : null,
            Subtitle = Fits(match.Subtitle, MetadataService.MaxTitle) ?? book.Subtitle,
            Description = Fits(match.Description, MetadataService.MaxDescription) ?? book.Description,
            Contributors = new List<ContributorEdit>(),
            Series = new List<SeriesEdit>(),
            Genres = new List<string>(),
            Tags = new List<string>(),
        };

        if (book.Contributors.Count > 0)
        {
            foreach (ContributorData contributor in book.Contributors)
            {
                edit.Contributors.Add(new ContributorEdit { Name = contributor.Name, Role = contributor.Role });
            }
        }
        else
        {
            foreach (string author in match.Authors)
            {
                AddContributor(edit, author, "aut");
            }
            foreach (MetadataContributor contributor in match.Contributors)
            {
                AddContributor(edit, contributor.Name, contributor.Role);
            }
        }

        if (book.Series.Count > 0)
        {
            foreach (SeriesEntryData series in book.Series)
            {
                edit.Series.Add(new SeriesEdit { Name = series.Name, Position = series.Position });
            }
        }
        else
        {
            (string name, double? position) = OpenLibraryParser.ParseSeries(match.Series);
            if (Fits(name, MetadataService.MaxName) != null)
            {
                edit.Series.Add(new SeriesEdit { Name = name, Position = position });
            }
        }

        List<string> existingGenres = _imports.GetGenreNames();
        List<string> sourceGenres = new List<string>();
        List<string> sourceTags = new List<string>();
        foreach (string name in match.Genres)
        {
            AddName(sourceGenres, GenreList.FromSource(name, existingGenres));
        }
        foreach (string subject in match.Subjects)
        {
            string genre = GenreList.Match(subject, existingGenres);
            AddName(genre == null ? sourceTags : sourceGenres, genre ?? subject);
        }
        edit.Genres.AddRange(sourceGenres.Count > 0 ? sourceGenres : book.Genres);
        edit.Tags.AddRange(book.Tags.Count > 0 ? book.Tags : sourceTags);
        return edit;
    }

    private static EditionEdit BuildEditionEdit(EditionData edition, MetadataMatch match)
    {
        string isbn = edition.Isbn;
        if (isbn == null || !match.Isbns.Contains(isbn))
        {
            isbn = match.Isbns.Find(i => i.Length == 13) ?? (match.Isbns.Count > 0 ? match.Isbns[0] : edition.Isbn);
        }
        return new EditionEdit
        {
            Publisher = Fits(match.Publisher, MetadataService.MaxName) ?? edition.Publisher,
            PublishedYear = match.PublishYear ?? edition.PublishedYear,
            PageCount = match.PageCount != null && match.PageCount <= MetadataService.MaxPageCount ? match.PageCount : edition.PageCount,
            Isbn = isbn,
            Language = edition.Language,
        };
    }

    private static void AddContributor(BookEdit edit, string name, string role)
    {
        if (Fits(name, MetadataService.MaxName) != null)
        {
            edit.Contributors.Add(new ContributorEdit { Name = name, Role = role });
        }
    }

    private static void AddName(List<string> names, string name)
    {
        if (Fits(name, MetadataService.MaxName) != null && !names.Exists(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase)))
        {
            names.Add(name);
        }
    }

    private CoverData StoreCover(byte[] image, long editionId)
    {
        CoverData cover = null;
        try
        {
            cover = _covers.StoreCover(image, CoverSource.Online);
            if (cover == null)
            {
                _log.Warn($"Open Library's cover for edition {editionId} couldn't be read; the current one is kept.");
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            _log.Warn($"Saving Open Library's cover for edition {editionId} failed; the current one is kept.", e);
        }
        return cover;
    }

    private static string Fits(string value, int max)
    {
        string trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) || trimmed.Length > max ? null : trimmed;
    }

    private static string Clean(string value)
    {
        string trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }
}
