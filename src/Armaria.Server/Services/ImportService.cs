using System;
using System.Collections.Generic;
using System.IO;
using Armaria.Server.DataAccess.Abstractions;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Formats;
using Armaria.Server.Formats.Cbz;
using Armaria.Server.Formats.Models;
using Armaria.Server.Services.Abstractions;
using Armaria.Server.Services.Models;
using Armaria.Server.Storage;
using Armaria.Server.Storage.Abstractions;

namespace Armaria.Server.Services;

public sealed class ImportService : IImportService
{
    private readonly IImportRepository _imports;
    private readonly IFileSystem _fileSystem;
    private readonly ICoverService _covers;
    private readonly ICoverQueue _coverQueue;

    public ImportService(IImportRepository imports, IFileSystem fileSystem, ICoverService covers, ICoverQueue coverQueue)
    {
        _imports = imports;
        _fileSystem = fileSystem;
        _covers = covers;
        _coverQueue = coverQueue;
    }

    public ImportResult ImportFile(ImportRequest request)
    {
        FileRead read = ReadFile(request.Library, request.RelativePath);
        ImportResult result = read.Status == ImportStatus.Imported
            ? Import(request, read)
            : new ImportResult { Status = read.Status, Problem = read.Problem, Info = read.Info };
        return result;
    }

    public FileRead ReadFile(LibraryData library, string relativePath)
    {
        FileRead result = new FileRead { RelativePath = relativePath };
        string fullPath = ResolveInsideRoot(library.RootPath, relativePath);
        result.Details = _fileSystem.GetFile(fullPath);
        if (result.Details == null)
        {
            result.Status = ImportStatus.Missing;
            result.Problem = "The file isn't there any more.";
        }
        else
        {
            using Stream stream = _fileSystem.OpenRead(fullPath);
            ReadResult read = BookFileReader.Read(stream);
            result.Info = read.Info;
            if (read.Status == ReadStatus.Unsupported)
            {
                result.Status = ImportStatus.Unsupported;
                result.Problem = read.Problem;
            }
            else if (read.Status == ReadStatus.Broken)
            {
                result.Status = ImportStatus.Broken;
                result.Problem = read.Problem;
            }
            else if (read.Info.Protection != FileProtection.None)
            {
                result.Status = ImportStatus.Protected;
                result.Problem = read.Info.Protection == FileProtection.Drm
                    ? "DRM-protected and can't be read."
                    : "Password-protected and can't be opened.";
            }
            else
            {
                result.Status = ImportStatus.Imported;
                result.Hashes = FileHasher.Compute(stream);
            }
        }
        return result;
    }

    public ComicInfoNames ReadComicInfo(LibraryData library, string relativePath)
    {
        ComicInfoNames names = null;
        string fullPath = ResolveInsideRoot(library.RootPath, relativePath);
        if (string.Equals(Path.GetExtension(relativePath), ".cbz", StringComparison.OrdinalIgnoreCase) && _fileSystem.GetFile(fullPath) != null)
        {
            using Stream stream = _fileSystem.OpenRead(fullPath);
            names = CbzReader.ReadComicInfoNames(stream);
        }
        return names;
    }

    public ImportResult Import(ImportRequest request, FileRead read)
    {
        if (read.Status != ImportStatus.Imported || read.RelativePath != request.RelativePath)
        {
            throw new ArgumentException("Only a readable file read for this request can be imported.", nameof(read));
        }
        ImportData data = BuildImport(request, read);
        ImportedIds ids = _imports.Import(data);
        // Saved with its original only; the worker makes the sizes.
        if (data.Cover != null)
        {
            _coverQueue.Enqueue(data.Cover);
        }
        return new ImportResult { Status = ImportStatus.Imported, Info = read.Info, Hashes = read.Hashes, Ids = ids };
    }

    public void StoreCover(FileRead read)
    {
        if (!read.CoverStored && read.Info != null)
        {
            read.StoredCover = StoreCover(read.Info.Cover);
            read.Info.Cover = null;
            read.CoverStored = true;
        }
    }

    private ImportData BuildImport(ImportRequest request, FileRead read)
    {
        BookFileInfo info = read.Info;
        FileHashes hashes = read.Hashes;
        FileDetails details = read.Details;
        ImportData data = new ImportData
        {
            Format = info.Format,
            StoredFile = new StoredFileData
            {
                LibraryId = request.Library.Id,
                RelativePath = request.RelativePath,
                Sha256 = hashes.Sha256,
                KoreaderMd5 = hashes.KoreaderMd5,
                SizeBytes = details.SizeBytes,
                ModifiedAt = details.ModifiedAt,
                UploadedByUserId = request.UploadedByUserId,
            },
            ExistingEditionId = request.ExistingEditionId,
            ExistingBookId = request.ExistingEditionId == null ? request.ExistingBookId : null,
        };
        foreach (ResourceInfo resource in info.Resources)
        {
            data.Resources.Add(new StoredFileResourceData
            {
                ResourceIndex = resource.Index,
                SizeBytes = resource.SizeBytes,
                EntryName = resource.EntryName,
                Width = resource.Width,
                Height = resource.Height,
                DoublePage = resource.DoublePage,
            });
        }

        if (request.ExistingEditionId == null)
        {
            data.Edition = new EditionData
            {
                Name = string.IsNullOrWhiteSpace(request.EditionName) ? "Standard" : request.EditionName.Trim(),
                PrivateToUserId = request.PrivateToUserId,
                Publisher = info.Publisher,
                PublishedYear = info.PublishedYear,
                Isbn = info.Isbn,
                Language = info.Language,
                PageCount = info.PageCount,
                LookupState = info.Isbn == null ? LookupState.NoIsbn : LookupState.Pending,
            };
            data.Cover = read.CoverStored ? read.StoredCover : StoreCover(info.Cover);
        }
        if (request.ExistingEditionId == null && request.ExistingBookId == null)
        {
            ImportDetails given = request.Details;
            string title = given?.Title ?? info.Title ?? MetadataRules.TitleFromFileName(request.RelativePath);
            data.Book = new BookData
            {
                Title = title,
                // The file's sort title goes with the file's title only.
                SortTitle = MetadataRules.SortTitle(title, title == info.Title ? info.SortTitle : null),
                Subtitle = info.Subtitle,
                Description = info.Description,
                ReadingDirection = info.ReadingDirection,
            };
            data.Comic = request.Comic;
            AddContributors(data, info, given?.Authors);
            if (given == null)
            {
                foreach (SeriesInfo series in info.Series)
                {
                    AddSeries(data, series.Name, series.Position);
                }
            }
            else
            {
                foreach (SeriesEdit series in given.Series)
                {
                    AddSeries(data, series.Name, series.Position);
                }
            }
            SplitSubjects(data, info.Subjects);
        }
        return data;
    }

    // The cover files are written before the database transaction, so a failed import can
    // leave orphan files but never a cover row without its files. A cover that can't be
    // decoded (corrupt, AVIF...) just means no cover; it never fails the import.
    private CoverData StoreCover(CoverImage embedded)
    {
        CoverData cover = null;
        if (embedded != null)
        {
            try
            {
                cover = _covers.StoreCover(embedded.Data, CoverSource.Embedded);
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                cover = null;
            }
        }
        return cover;
    }

    // The file's contributors, or, with authors given, those authors first and then the
    // file's contributors that aren't authors. A given author is named as given; one the
    // file also names keeps the file's sort name for them.
    private static void AddContributors(ImportData data, BookFileInfo info, List<string> authors)
    {
        foreach (string author in authors ?? new List<string>())
        {
            ContributorInfo known = info.Contributors.Find(c => c.Role == "aut"
                && string.Equals(MetadataRules.DisplayName(c.Name), author, StringComparison.OrdinalIgnoreCase));
            string sortName = known == null ? null : MetadataRules.AuthorSortName(MetadataRules.DisplayName(known.Name), known.Name, known.SortName);
            AddContributor(data, new ContributorInfo { Name = author, SortName = sortName, Role = "aut" });
        }
        foreach (ContributorInfo contributor in info.Contributors)
        {
            if (authors == null || contributor.Role != "aut")
            {
                AddContributor(data, contributor);
            }
        }
    }

    private static void AddContributor(ImportData data, ContributorInfo contributor)
    {
        string display = MetadataRules.DisplayName(contributor.Name);
        bool duplicate = data.Contributors.Exists(c => c.Role == contributor.Role
            && string.Equals(c.Name, display, StringComparison.OrdinalIgnoreCase));
        if (!duplicate)
        {
            data.Contributors.Add(new ContributorData
            {
                Name = display,
                SortName = MetadataRules.AuthorSortName(display, contributor.Name, contributor.SortName),
                Role = contributor.Role,
            });
        }
    }

    private static void AddSeries(ImportData data, string name, double? position)
    {
        if (!data.Series.Exists(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            data.Series.Add(new SeriesEntryData { Name = name, SortName = MetadataRules.SortTitle(name, null), Position = position });
        }
    }

    // A subject is a genre when it matches the built-in list or a genre already stored;
    // everything else is a tag.
    private void SplitSubjects(ImportData data, List<string> subjects)
    {
        List<string> existingGenres = subjects.Count == 0 ? new List<string>() : _imports.GetGenreNames();
        foreach (string subject in subjects)
        {
            string genre = GenreList.Match(subject, existingGenres);
            if (genre != null)
            {
                AddDistinct(data.Genres, genre);
            }
            else
            {
                AddDistinct(data.Tags, subject);
            }
        }
    }

    private static void AddDistinct(List<string> list, string value)
    {
        if (!list.Exists(v => string.Equals(v, value, StringComparison.OrdinalIgnoreCase)))
        {
            list.Add(value);
        }
    }

    // Relative paths come from the scanner or upload code, but never trust them to stay
    // inside the library: "../" or an absolute path would escape the root.
    internal static string ResolveInsideRoot(string root, string relativePath)
    {
        string full = Path.GetFullPath(Path.Combine(root, relativePath ?? ""));
        string prefix = Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar;
        if (string.IsNullOrEmpty(relativePath) || Path.IsPathRooted(relativePath) || !full.StartsWith(prefix, StringComparison.Ordinal))
        {
            throw new ArgumentException($"'{relativePath}' isn't a path inside the library.", nameof(relativePath));
        }
        return full;
    }
}
