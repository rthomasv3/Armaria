using System;
using System.Collections.Generic;
using System.IO;
using Armaria.Server.DataAccess.Abstractions;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Formats.Models;
using Armaria.Server.Imaging;
using Armaria.Server.Live;
using Armaria.Server.Logging.Abstractions;
using Armaria.Server.Scanning;
using Armaria.Server.Scanning.Models;
using Armaria.Server.Services.Abstractions;
using Armaria.Server.Services.Models;
using Armaria.Server.Storage;
using Armaria.Server.Storage.Abstractions;

namespace Armaria.Server.Services;

public sealed class UploadPlacementService : IUploadPlacementService
{
    public const int MaxAuthors = 50;
    public const int MaxSeries = 20;

    private readonly IUploadService _uploads;
    private readonly ILibraryRepository _libraries;
    private readonly IUploadRepository _matches;
    private readonly IImportService _imports;
    private readonly IFileSystem _files;
    private readonly ILiveHints _hints;
    private readonly ILookupQueue _lookups;
    private readonly ILogService _log;

    public UploadPlacementService(IUploadService uploads, ILibraryRepository libraries, IUploadRepository matches, IImportService imports,
        IFileSystem files, ILiveHints hints, ILookupQueue lookups, ILogService log)
    {
        _uploads = uploads;
        _libraries = libraries;
        _matches = matches;
        _imports = imports;
        _files = files;
        _hints = hints;
        _lookups = lookups;
        _log = log;
    }

    public UploadPreview Preview(UserData user, string id, long? bookId, UploadFields fields)
    {
        UploadPreview preview = new UploadPreview { Status = UploadPreviewStatus.NotFound };
        StagedUpload upload = _uploads.Get(user, id);
        LibraryData library = upload == null ? null : _libraries.GetVisible(upload.LibraryId, user.Id);
        if (library == null)
        {
            // No such upload, or its library was removed or taken from this user meanwhile.
        }
        else if (!upload.Complete)
        {
            preview.Status = UploadPreviewStatus.Incomplete;
        }
        else if (fields != null && !Valid(fields))
        {
            preview.Status = UploadPreviewStatus.InvalidFields;
        }
        else
        {
            FileRead read = ReadOnce(library, upload);
            UploadMatchBookData book = bookId == null ? null : _matches.GetBook(bookId.Value);
            if (read.Status == ImportStatus.Missing || _uploads.Get(user, id) == null)
            {
                // The staged file is gone (swept, or removed by hand): the upload is over.
                _uploads.Cancel(user, id);
            }
            else if (bookId != null && (book == null || book.LibraryId != library.Id || UsedFiles(book).Count == 0))
            {
                preview.Status = UploadPreviewStatus.BookNotFound;
            }
            else
            {
                preview.Status = UploadPreviewStatus.Success;
                preview.Upload = upload;
                preview.Library = library;
                preview.Format = read.Info?.Format;
                preview.Fields = fields == null ? Propose(library, upload, read) : Tidy(fields);
                preview.Plan = Plan(library, read, preview.Fields, book);
            }
        }
        return preview;
    }

    public UploadAddResult Add(UserData user, string id, long? bookId, UploadFields fields)
    {
        UploadPreview preview = Preview(user, id, bookId, fields);
        UploadAddResult result = new UploadAddResult { Status = UploadAddStatus.NotReady, Preview = preview };
        if (preview.Status == UploadPreviewStatus.Success && preview.Plan.Outcome != UploadOutcome.Add)
        {
            result.Status = UploadAddStatus.NotAddable;
        }
        else if (preview.Status == UploadPreviewStatus.Success)
        {
            StagedUpload upload = preview.Upload;
            upload.Gate.Wait();
            try
            {
                // Added or cancelled while this one waited (Add pressed twice)?
                if (_uploads.Get(user, id) == null)
                {
                    preview.Status = UploadPreviewStatus.NotFound;
                }
                else
                {
                    Place(user, preview, result);
                }
            }
            finally
            {
                upload.Gate.Release();
            }
        }
        return result;
    }

    public UploadCover GetCover(UserData user, string id)
    {
        return _uploads.Get(user, id)?.Cover;
    }

    public UploadBookCheck CheckBook(UserData user, long libraryId, long bookId)
    {
        LibraryData library = _libraries.GetVisible(libraryId, user.Id);
        UploadMatchBookData book = library == null ? null : _matches.GetBook(bookId);
        bool found = book != null && book.LibraryId == library.Id && UsedFiles(book).Count > 0;
        return new UploadBookCheck
        {
            Found = found,
            Problem = found && library.Type == LibraryType.Books && OwnFolder(book) == null ? LooseBookDetail(book) : null,
        };
    }

    // The gate is held. Moves the file to its planned path, then records it.
    private void Place(UserData user, UploadPreview preview, UploadAddResult result)
    {
        StagedUpload upload = preview.Upload;
        LibraryData library = preview.Library;
        UploadPlan plan = preview.Plan;
        string destination = ImportService.ResolveInsideRoot(library.RootPath, plan.RelativePath);
        bool moved = false;
        try
        {
            // The move makes the book's folders, so first: the library's folder is still
            // there, and so is the file waiting in it. Otherwise a share that went away
            // since the upload would get folders made in its place.
            LibraryFolder.RequireThere(_files, _libraries, library);
            if (!_files.FileExists(upload.Path))
            {
                throw new FileNotFoundException($"The uploaded file {upload.Path} isn't there");
            }
            _files.MoveFile(upload.Path, destination);
            moved = true;
        }
        catch (Exception e) when (WriteProblems.IsWriteFailure(e))
        {
            if (FileIsThere(destination) && FileIsThere(upload.Path))
            {
                result.Status = UploadAddStatus.NameTaken;
            }
            else
            {
                result.Status = UploadAddStatus.NotWritable;
                result.Problem = WriteProblems.Of(e);
                _log.Warn($"Library \"{library.Name}\": {user.Username}'s upload of \"{upload.FileName}\" couldn't be saved as {destination} ({e.Message})");
            }
        }

        if (moved)
        {
            FileDetails details = DetailsOf(destination);
            if (details != null)
            {
                Record(user, preview, details, destination, result);
            }
            else
            {
                // Moved, and out of reach before it could be looked at (the share dropped):
                // the next scan takes it in as it would any file put there.
                _log.Warn($"Library \"{library.Name}\": {user.Username}'s upload was saved as {destination} but can't be reached now; the next scan will add it");
                _uploads.Cancel(user, upload.Id);
                result.Status = UploadAddStatus.Failed;
            }
        }
    }

    private void Record(UserData user, UploadPreview preview, FileDetails moved, string destination, UploadAddResult result)
    {
        StagedUpload upload = preview.Upload;
        LibraryData library = preview.Library;
        UploadPlan plan = preview.Plan;
        // What was read while it was staged, now at its own path.
        FileRead read = new FileRead
        {
            Status = ImportStatus.Imported,
            RelativePath = plan.RelativePath,
            Details = moved,
            Info = upload.Read.Info,
            Hashes = upload.Read.Hashes,
        };
        bool newBook = plan.ExistingEditionId == null && plan.ExistingBookId == null;
        ImportRequest request = new ImportRequest
        {
            Library = library,
            RelativePath = plan.RelativePath,
            ExistingEditionId = plan.ExistingEditionId,
            ExistingBookId = plan.ExistingEditionId == null ? plan.ExistingBookId : null,
            EditionName = plan.EditionName,
            Comic = newBook ? plan.Comic : null,
            UploadedByUserId = user.Id,
            // A comic's book is named by its file; a book's by what was typed.
            Details = newBook && library.Type == LibraryType.Books
                ? new ImportDetails { Title = preview.Fields.Title, Authors = preview.Fields.Authors, Series = preview.Fields.Series }
                : null,
        };

        ImportedIds ids = null;
        try
        {
            ids = _imports.Import(request, read).Ids;
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // A scan that was already walking the library may have found the file in the
            // moment between the move and here, and recorded it first.
            UploadMatchFileData scanned = _matches.GetFilesInFolder(library.Id, FolderOf(plan.RelativePath))
                .Find(file => file.RelativePath == plan.RelativePath && file.FileId != 0);
            if (scanned != null)
            {
                ids = new ImportedIds { BookId = scanned.BookId, EditionId = scanned.EditionId, FileId = scanned.FileId, StoredFileId = scanned.StoredFileId };
                newBook = false;
            }
            else
            {
                _log.Error($"Library \"{library.Name}\": {user.Username}'s upload was saved as {destination} but couldn't be recorded.", e);
                MoveBack(user, upload, destination);
                result.Status = UploadAddStatus.Failed;
            }
        }

        if (ids != null)
        {
            result.Status = UploadAddStatus.Added;
            result.BookId = ids.BookId;
            result.EditionId = ids.EditionId;
            result.RelativePath = plan.RelativePath;
            result.Title = plan.BookTitle ?? request.Details?.Title ?? read.Info.Title ?? MetadataRules.TitleFromFileName(plan.RelativePath);
            if (newBook)
            {
                _hints.BooksAdded(ids.BookId);
            }
            else
            {
                _hints.BooksUpdated(ids.BookId);
            }
            // A new edition with an ISBN waits for the online lookup, as after a scan.
            _lookups.Wake();
            _log.Info($"{user.Username} uploaded \"{result.Title}\" ({FormatName(read.Info.Format)}, {SizeText(moved.SizeBytes)}) to {library.Name}, saved as {plan.RelativePath}");
            // The staged file has left; this only forgets the upload.
            _uploads.Cancel(user, upload.Id);
        }
    }

    // So Add can be tried again. If even that fails the file stays where it is, and the
    // next scan takes it in as it would any file put there.
    private void MoveBack(UserData user, StagedUpload upload, string destination)
    {
        try
        {
            _files.MoveFile(destination, upload.Path);
        }
        catch (Exception e) when (WriteProblems.IsWriteFailure(e))
        {
            _log.Warn($"Couldn't move {destination} back to {upload.Path} ({e.Message}); the next scan will add it");
            _uploads.Cancel(user, upload.Id);
        }
    }

    private FileDetails DetailsOf(string path)
    {
        FileDetails details;
        try
        {
            details = _files.GetFile(path);
        }
        catch (Exception e) when (WriteProblems.IsWriteFailure(e))
        {
            details = null;
        }
        return details;
    }

    private bool FileIsThere(string path)
    {
        bool there;
        try
        {
            there = _files.FileExists(path);
        }
        catch (Exception e) when (WriteProblems.IsWriteFailure(e))
        {
            there = false;
        }
        return there;
    }

    // "640 KB", "2.1 MB", "1.00 GB".
    private static string SizeText(long bytes)
    {
        System.Globalization.CultureInfo invariant = System.Globalization.CultureInfo.InvariantCulture;
        string text;
        if (bytes < 1024 * 1024)
        {
            text = Math.Max(1, bytes / 1024).ToString(invariant) + " KB";
        }
        else if (bytes < 1024L * 1024 * 1024)
        {
            text = (bytes / (1024.0 * 1024)).ToString("0.0", invariant) + " MB";
        }
        else
        {
            text = (bytes / (1024.0 * 1024 * 1024)).ToString("0.00", invariant) + " GB";
        }
        return text;
    }

    // The file is read and hashed once; every later preview of the upload reuses it.
    private FileRead ReadOnce(LibraryData library, StagedUpload upload)
    {
        FileRead read;
        upload.Gate.Wait();
        try
        {
            read = upload.Read;
            if (read == null)
            {
                read = Read(library, upload, out bool readFailed);
                if (read.Status != ImportStatus.Missing && !readFailed)
                {
                    upload.Cover = SmallCover(read.Info?.Cover);
                    upload.Read = read;
                }
            }
        }
        finally
        {
            upload.Gate.Release();
        }
        return read;
    }

    // As the scanner reads a file: one that can't be opened is treated as broken, and one
    // whose content is the wrong kind for the library is unsupported there.
    private FileRead Read(LibraryData library, StagedUpload upload, out bool readFailed)
    {
        string relativePath = UploadService.FolderName + "/" + Path.GetFileName(upload.Path);
        FileRead read;
        readFailed = false;
        try
        {
            read = _imports.ReadFile(library, relativePath);
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
        {
            // Not kept: a share's hiccup may be over by the next try.
            readFailed = true;
            read = new FileRead { RelativePath = relativePath, Status = ImportStatus.Broken, Problem = $"It couldn’t be read ({e.Message})." };
        }
        string mismatch = read.Status == ImportStatus.Imported ? FileClassifier.FormatMismatch(read.Info.Format, library.Type) : null;
        if (mismatch != null)
        {
            read.Status = ImportStatus.Unsupported;
            read.Problem = mismatch;
        }
        return read;
    }

    // A cover that can't be decoded just means no picture in the dialog.
    private static UploadCover SmallCover(CoverImage embedded)
    {
        UploadCover cover = null;
        if (embedded != null)
        {
            try
            {
                (byte[] Jpeg, int Width, int Height)? small = CoverProcessor.ProcessSmall(embedded.Data);
                cover = small == null ? null : new UploadCover { Jpeg = small.Value.Jpeg, Width = small.Value.Width, Height = small.Value.Height };
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                cover = null;
            }
        }
        return cover;
    }

    // What the file says about itself, the way a scan would take it: a book's title, authors
    // and series from its metadata (the title from its name when it has none); a comic's
    // series and number from its name by the Comics naming convention, then from ComicInfo.
    private static UploadFields Propose(LibraryData library, StagedUpload upload, FileRead read)
    {
        UploadFields fields = new UploadFields();
        BookFileInfo info = read.Info;
        if (library.Type == LibraryType.Comics)
        {
            ComicName name = ComicNaming.Parse(upload.FileName, info?.Comic);
            fields.ComicSeries = name.Series;
            FillNumber(fields, name);
            if (name.VolumeNumber == name.ChapterNumber && name.VolumeNumber != null && ComicNaming.Parse(upload.FileName, null).IsSpecial)
            {
                // Both numbers are ComicInfo's and they're the same: a volume, tagged both ways.
                fields.Kind = UploadComicKind.Volume;
            }
            fields.Edition = UploadNaming.EditionOrNull(name.Edition);
        }
        else
        {
            fields.Title = Clean(info?.Title) ?? MetadataRules.TitleFromFileName(upload.FileName);
            foreach (ContributorInfo contributor in info?.Contributors ?? new List<ContributorInfo>())
            {
                string name = Clean(contributor.Name);
                if (contributor.Role == "aut" && name != null)
                {
                    AddDistinct(fields.Authors, MetadataRules.DisplayName(name));
                }
            }
            foreach (SeriesInfo series in info?.Series ?? new List<SeriesInfo>())
            {
                if (Clean(series.Name) != null)
                {
                    fields.Series.Add(new SeriesEdit { Name = series.Name.Trim(), Position = series.Position });
                }
            }
        }
        return fields;
    }

    // The dialog has one number. A file with both a volume and a chapter is a chapter file:
    // its chapter is what tells it from the others.
    private static void FillNumber(UploadFields fields, ComicName name)
    {
        if (name.ChapterNumber != null)
        {
            fields.Kind = UploadComicKind.Chapter;
            fields.Number = UploadNaming.NumberText(name.ChapterNumber.Value);
        }
        else if (name.VolumeNumber != null)
        {
            fields.Kind = name.VolumeKind == VolumeKind.Issue ? UploadComicKind.Issue : UploadComicKind.Volume;
            fields.Number = UploadNaming.NumberText(name.VolumeNumber.Value);
        }
        else
        {
            fields.Kind = UploadComicKind.None;
            fields.Number = "";
        }
    }

    private static bool Valid(UploadFields fields)
    {
        bool valid = !TooLong(fields.Title, MetadataService.MaxTitle) && !TooLong(fields.Edition, MetadataService.MaxName)
            && !TooLong(fields.ComicSeries, MetadataService.MaxName) && !TooLong(fields.Number, UploadNaming.MaxNumberLength)
            && (fields.Authors?.Count ?? 0) <= MaxAuthors && (fields.Series?.Count ?? 0) <= MaxSeries;
        foreach (string author in fields.Authors ?? new List<string>())
        {
            valid = valid && !TooLong(author, MetadataService.MaxName);
        }
        foreach (SeriesEdit series in fields.Series ?? new List<SeriesEdit>())
        {
            valid = valid && series != null && !TooLong(series.Name, MetadataService.MaxName);
        }
        return valid;
    }

    // The fields as sent, without stray spaces, empty rows or the same author twice.
    private static UploadFields Tidy(UploadFields sent)
    {
        UploadFields fields = new UploadFields
        {
            Title = Clean(sent.Title) ?? "",
            Edition = Clean(sent.Edition),
            ComicSeries = Clean(sent.ComicSeries) ?? "",
            Kind = sent.Kind,
            Number = sent.Kind == UploadComicKind.None ? "" : Clean(sent.Number) ?? "",
        };
        foreach (string author in sent.Authors ?? new List<string>())
        {
            if (Clean(author) != null)
            {
                AddDistinct(fields.Authors, author.Trim());
            }
        }
        foreach (SeriesEdit series in sent.Series ?? new List<SeriesEdit>())
        {
            if (Clean(series.Name) != null)
            {
                fields.Series.Add(new SeriesEdit { Name = series.Name.Trim(), Position = series.Position });
            }
        }
        return fields;
    }

    private UploadPlan Plan(LibraryData library, FileRead read, UploadFields fields, UploadMatchBookData fixedBook)
    {
        UploadPlan plan;
        if (read.Status != ImportStatus.Imported)
        {
            plan = CantAdd(read);
        }
        else
        {
            List<UploadMatchFileData> same = _matches.FindSameFile(library.Id, read.Hashes.Sha256);
            if (same.Count > 0)
            {
                plan = Duplicate(same);
            }
            else if (library.Type == LibraryType.Comics)
            {
                plan = PlanComic(library, read, fields, fixedBook);
            }
            else
            {
                plan = PlanBook(library, read, fields, fixedBook);
            }
            // Meant for one book: never added as, or to, another.
            if (fixedBook != null && plan.Outcome == UploadOutcome.Add && plan.BookId != fixedBook.Id)
            {
                plan = NotThisBook("another-book",
                    $"Armaria’s naming rules would make this file a different book, not part of {fixedBook.Title}. "
                    + "To add it that way, use Upload on the library’s page.");
            }
        }
        return plan;
    }

    private static UploadPlan NotThisBook(string code, string detail)
    {
        return new UploadPlan { Outcome = UploadOutcome.Stop, Code = code, Title = "Can’t be added to this book", Detail = detail };
    }

    // A file joins a book by sitting in the folder named after it, so a book whose file is
    // loose can't be given another. Names the folder that would do: one of its own, where
    // the file is now.
    private static string LooseBookDetail(UploadMatchBookData book)
    {
        string path = UsedFiles(book)[0].RelativePath;
        string name = FileName(path);
        string parent = FolderOf(path);
        string own = (parent.Length == 0 ? "" : parent + "/") + FileClassifier.WithoutExtension(name) + "/" + name;
        return $"{book.Title} can’t take another format or edition, because its file isn’t in a folder of its own. "
            + $"Move the file to {own} and scan the library; the book and your place in it are kept. "
            + "To add a file as a separate book, use Upload on the library’s page.";
    }

    private static UploadPlan CantAdd(FileRead read)
    {
        string detail;
        if (read.Status == ImportStatus.Protected)
        {
            detail = read.Info?.Protection == FileProtection.Drm
                ? "This file has DRM, which Armaria can’t read."
                : "This file is password-protected, so Armaria can’t open it.";
        }
        else if (read.Status == ImportStatus.Unsupported)
        {
            detail = read.Problem;
        }
        else
        {
            detail = $"This file can’t be read. {read.Problem}";
        }
        return new UploadPlan { Outcome = UploadOutcome.Stop, Code = "cant-add", Title = "Can’t be added", Detail = detail };
    }

    private static UploadPlan Duplicate(List<UploadMatchFileData> same)
    {
        UploadMatchFileData used = same.Find(file => file.FileId != 0);
        return new UploadPlan
        {
            Outcome = UploadOutcome.Stop,
            Code = "duplicate",
            Title = "Already in your library",
            Detail = used == null
                ? $"This same file is already in this library’s folder, as {same[0].RelativePath}."
                : $"This is the same file as {used.BookTitle}’s {FormatName(used.Format)}.",
            BookId = used?.BookId,
            BookTitle = used?.BookTitle,
        };
    }

    // Books: Author/Title/Title.ext, or into the folder of the book it belongs to.
    private UploadPlan PlanBook(LibraryData library, FileRead read, UploadFields fields, UploadMatchBookData fixedBook)
    {
        UploadPlan plan;
        FileFormat format = read.Info.Format;
        if (fixedBook != null)
        {
            // Meant for this book: its name is the file's name.
            fields.Title = fixedBook.Title;
            fields.Authors = new List<string>(fixedBook.Authors);
            fields.Series = new List<SeriesEdit>();
        }

        if (fixedBook != null && OwnFolder(fixedBook) == null)
        {
            plan = NotThisBook("loose-book", LooseBookDetail(fixedBook));
        }
        else if (fields.Title.Length == 0)
        {
            plan = Ask("needs-title", "Give the book a title", null);
        }
        else
        {
            string edition = UploadNaming.EditionOrNull(fields.Edition);
            UploadMatchBookData known = fixedBook ?? FindBook(library, fields);
            string folder = known == null ? null : OwnFolder(known);
            bool loose = known != null && folder == null;
            if (folder == null)
            {
                string title = UploadNaming.SafeName(fields.Title);
                string author = fields.Authors.Count == 0 ? "" : UploadNaming.SafeName(fields.Authors[0]);
                List<string> parts = new List<string>();
                if (author.Length > 0)
                {
                    parts.Add(author);
                }
                parts.Add(title.Length == 0 ? "Untitled" : title);
                folder = ResolveFolder(library.RootPath, parts, name => name);
            }
            string fileName = UploadNaming.BookFileName(BookGrouper.FolderName(folder), edition, format);
            BookGrouper.MatchFolder(folder, fileName, out string editionName);

            // The book a scan would put a file at this path in: the one whose files are
            // named after this folder.
            List<UploadMatchFileData> inFolder = _matches.GetFilesInFolder(library.Id, folder);
            UploadMatchBookData target = Owner(inFolder, file => BookGrouper.MatchFolder(folder, FileName(file.RelativePath), out _));
            if (target != null)
            {
                plan = Join(target, editionName, format, target.Title, true);
            }
            else if (loose)
            {
                plan = Add("separate-book", "A separate book",
                    $"{known.Title} is already in this library, but its file isn’t in a folder of its own, so this can’t be added to it as another format.");
                plan.EditionName = editionName;
            }
            else
            {
                plan = Add("new-book", $"New book in {library.Name}", null);
                plan.EditionName = editionName;
            }
            Finish(plan, library, folder, fileName, inFolder, true, edition != null);
        }
        return plan;
    }

    // Comics: Series/Series v03.ext in the series' main folder, or beside the file of the
    // book it's meant for.
    private UploadPlan PlanComic(LibraryData library, FileRead read, UploadFields fields, UploadMatchBookData fixedBook)
    {
        UploadPlan plan = null;
        FileFormat format = read.Info.Format;
        string edition = UploadNaming.EditionOrNull(fields.Edition);
        string folder = null;
        string fileName = null;

        UploadMatchFileData beside = fixedBook == null ? null : UsedFiles(fixedBook).Find(file => file.RelativePath.Contains('/'));
        if (beside != null)
        {
            // Named like the book's own file, so the two are the same book to any scan.
            folder = FolderOf(beside.RelativePath);
            ComicName own = ComicNaming.Parse(beside.RelativePath, null);
            string stem = own.TitleHint ?? FileClassifier.WithoutExtension(FileName(beside.RelativePath));
            fileName = stem + (own.IsSpecial || edition == null ? "" : " - " + edition) + UploadNaming.Extension(format);
        }
        else
        {
            if (fixedBook != null)
            {
                // Its file is loose in the library's folder: a series folder named as that
                // file is read, where a scan joins the two by series and number.
                UploadMatchFileData loose = UsedFiles(fixedBook)[0];
                ComicName own = ComicNaming.Parse(loose.RelativePath, ComicInfoOf(library, loose.RelativePath));
                fields.ComicSeries = own.Series;
                FillNumber(fields, own);
            }
            string series = UploadNaming.SafeSeriesName(fields.ComicSeries);
            if (series.Length == 0)
            {
                plan = Ask("needs-series", "Give the series a name", null);
            }
            else if (fields.Kind != UploadComicKind.None && !UploadNaming.IsNumber(fields.Number))
            {
                plan = Ask("needs-number", $"Give the {fields.Kind.ToString().ToLowerInvariant()} a number", "Or choose None for a one-shot or a Special.");
            }
            else
            {
                folder = ResolveFolder(library.RootPath, new List<string> { series }, SeriesOf);
                fileName = UploadNaming.ComicFileName(folder, fields.Kind, fields.Number, edition, format);
            }
        }

        if (plan == null)
        {
            string path = folder + "/" + fileName;
            // What the scanner reads from that path, ComicInfo included: the truth about
            // where the book will sit, whatever the fields meant.
            ComicName name = ComicNaming.Parse(path, read.Info.Comic);
            bool marked = !ComicNaming.Parse(path, null).IsSpecial;
            if (name.Problem != null || (beside == null && !Agrees(name, fields, edition, marked)))
            {
                plan = Ask("name-unusable", "That name can’t be used",
                    "Armaria’s naming rules would read part of the series or edition name as a number. Change it and try again.");
            }
            else
            {
                if (beside != null)
                {
                    fields.ComicSeries = name.Series;
                    FillNumber(fields, name);
                }
                plan = PlanComicAt(library, folder, fileName, name, format, marked, edition != null);
                if (fields.Kind == UploadComicKind.None && !name.IsSpecial && plan.Detail == null)
                {
                    plan.Detail = "The number comes from the file’s own details.";
                }
            }
        }
        return plan;
    }

    private UploadPlan PlanComicAt(LibraryData library, string folder, string fileName, ComicName name, FileFormat format, bool marked,
        bool editionGiven)
    {
        UploadPlan plan;
        string stored = _matches.FindSeriesName(library.Id, name.Series);
        string series = stored ?? name.Series;
        List<UploadMatchFileData> inFolder = _matches.GetFilesInFolder(library.Id, folder);
        UploadMatchBookData target;
        if (name.IsSpecial)
        {
            // A Special is told from the series' others by its file's name alone, wherever
            // that file is (loose in the library's folder, or in the series' own).
            target = _matches.FindComics(library.Id, name.Series, name.SeriesEdition, null, null).Find(book => UsedFiles(book).Exists(file =>
            {
                ComicName other = ComicNaming.Parse(file.RelativePath, null);
                return other.Problem == null && string.Equals(other.TitleHint, name.TitleHint, StringComparison.OrdinalIgnoreCase);
            }));
        }
        else
        {
            target = _matches.FindComics(library.Id, name.Series, name.SeriesEdition, name.VolumeNumber, name.ChapterNumber)
                .Find(book => UsedFiles(book).Count > 0);
        }

        string what = name.IsSpecial ? null : What(name);
        if (target != null)
        {
            plan = Join(target, name.Edition, format, name.IsSpecial ? target.Title : $"{series} {what}", marked);
        }
        else if (name.IsSpecial)
        {
            plan = stored == null
                ? Add("one-shot", $"A one-shot: {series}", null)
                : Add("special", $"A Special in {series}", null);
        }
        else
        {
            plan = stored == null
                ? Add("new-series", $"New series: {series}, {what}", null)
                : Add("new-in-series", $"{char.ToUpperInvariant(what[0])}{what.Substring(1)} of {series}", null);
        }
        if (plan.ExistingEditionId == null)
        {
            plan.EditionName = name.Edition;
        }
        if (plan.ExistingEditionId == null && plan.ExistingBookId == null)
        {
            plan.Comic = new ComicPlacementData
            {
                SeriesName = name.Series,
                SeriesSortName = MetadataRules.SortTitle(name.Series, null),
                SeriesEditionName = name.SeriesEdition,
                VolumeNumber = name.VolumeNumber,
                VolumeKind = name.VolumeKind,
                ChapterNumber = name.ChapterNumber,
            };
        }
        Finish(plan, library, folder, fileName, inFolder, marked, editionGiven);
        return plan;
    }

    // The file goes with a book that's there: as another format of the edition it names, as
    // a new edition, or not at all while that edition already has this format.
    private static UploadPlan Join(UploadMatchBookData book, string editionName, FileFormat format, string subject, bool canNameEdition)
    {
        UploadPlan plan;
        bool standard = string.Equals(editionName, FileClassifier.StandardEdition, StringComparison.OrdinalIgnoreCase);
        // The first edition with the name, as the scanner picks.
        UploadMatchFileData first = UsedFiles(book).Find(file => string.Equals(file.EditionName, editionName, StringComparison.OrdinalIgnoreCase));
        List<UploadMatchFileData> files = first == null ? new List<UploadMatchFileData>() : UsedFiles(book).FindAll(file => file.EditionId == first.EditionId);
        string whose = standard ? subject : $"The {first?.EditionName ?? editionName} edition of {subject}";
        if (first == null)
        {
            plan = Add("another-edition", $"Another edition of {subject}: {editionName}", null);
            plan.ExistingBookId = book.Id;
            plan.EditionName = editionName;
        }
        else if (files.Exists(file => file.Format == format))
        {
            string another = standard ? "an edition name" : "another edition name";
            string wayOut;
            if (!canNameEdition)
            {
                wayOut = "Give this one a number, or cancel.";
            }
            else if (files.TrueForAll(file => file.Format != format || file.MissingSince != null))
            {
                // Its row is kept for a week in case the file comes back.
                wayOut = $"That file is missing from the library’s folder right now. Put it back there, or give this one {another}.";
            }
            else
            {
                wayOut = $"To keep both, give this one {another}.";
            }
            plan = Ask("needs-edition", $"{whose} already has {WithArticle(format)}", wayOut);
            plan.NeedsEdition = canNameEdition;
        }
        else
        {
            plan = Add("another-format", $"Another format of {subject}", $"{whose} is in this library as {FormatList(files)}. This adds the {FormatName(format)}.");
            plan.ExistingEditionId = first.EditionId;
            plan.EditionName = first.EditionName;
        }
        plan.BookId = book.Id;
        plan.BookTitle = book.Title;
        return plan;
    }

    // Says where the file would be saved, and holds a plan back when that name is taken by
    // something else (a file Armaria doesn't have as a book, or couldn't read).
    private void Finish(UploadPlan plan, LibraryData library, string folder, string fileName, List<UploadMatchFileData> inFolder,
        bool canNameEdition, bool editionGiven)
    {
        string path = folder + "/" + fileName;
        if (plan.Outcome == UploadOutcome.Add && Taken(library, folder, fileName, inFolder))
        {
            plan.Outcome = UploadOutcome.Ask;
            plan.Code = "name-taken";
            plan.Title = "A file with that name is already there";
            plan.Detail = canNameEdition
                ? $"{path} is in the library’s folder, though not as one of its books. To add this one too, give it an edition name."
                : $"{path} is in the library’s folder, though not as one of its books.";
            plan.NeedsEdition = canNameEdition;
            plan.ExistingEditionId = null;
            plan.ExistingBookId = null;
        }
        plan.RelativePath = path;
        plan.NeedsEdition = plan.NeedsEdition || (canNameEdition && editionGiven);
    }

    // A share usually ignores capitals, so names are compared that way.
    private bool Taken(LibraryData library, string folder, string fileName, List<UploadMatchFileData> inFolder)
    {
        bool taken = inFolder.Exists(file => string.Equals(FileName(file.RelativePath), fileName, StringComparison.OrdinalIgnoreCase));
        if (!taken)
        {
            try
            {
                taken = _files.ListFiles(Path.Combine(library.RootPath, folder))
                    .Exists(file => string.Equals(file.Name, fileName, StringComparison.OrdinalIgnoreCase));
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                // Can't be told now; Add never overwrites.
                taken = false;
            }
        }
        return taken;
    }

    // The folders as they'll be used: one that's already there is reused whatever its
    // capitals (a share usually ignores them), so no "frank herbert" is made beside
    // "Frank Herbert". read gives what a folder's name stands for (a series folder's
    // underscores are spaces).
    private string ResolveFolder(string root, List<string> names, Func<string, string> read)
    {
        List<string> resolved = new List<string>();
        string current = root;
        bool exists = true;
        foreach (string name in names)
        {
            string found = exists ? ExistingFolder(current, name, read) : null;
            exists = found != null;
            resolved.Add(found ?? name);
            current = Path.Combine(current, found ?? name);
        }
        return string.Join('/', resolved);
    }

    // The folder itself when it's there, else the first (by name) that differs only in
    // capitals; null when there's none, or the folder can't be listed.
    private string ExistingFolder(string parent, string name, Func<string, string> read)
    {
        string found = null;
        try
        {
            foreach (FileDetails folder in _files.ListDirectories(parent))
            {
                bool same = !FileClassifier.IsHidden(folder.Name) && string.Equals(read(folder.Name), name, StringComparison.OrdinalIgnoreCase);
                if (same && folder.Name == name)
                {
                    found = name;
                }
                else if (same && found != name && (found == null || string.CompareOrdinal(folder.Name, found) < 0))
                {
                    found = folder.Name;
                }
            }
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
        {
            found = null;
        }
        return found;
    }

    // The book with this title by one of these authors (or, like the upload, by nobody);
    // one in a folder of its own before one that's a loose file.
    private UploadMatchBookData FindBook(LibraryData library, UploadFields fields)
    {
        UploadMatchBookData found = null;
        foreach (UploadMatchBookData book in _matches.FindBooksByTitle(library.Id, fields.Title))
        {
            bool sameAuthor = book.Authors.Count == 0 && fields.Authors.Count == 0
                || book.Authors.Exists(author => fields.Authors.Exists(typed => string.Equals(typed, author, StringComparison.OrdinalIgnoreCase)));
            if (sameAuthor && UsedFiles(book).Count > 0 && (found == null || (OwnFolder(found) == null && OwnFolder(book) != null)))
            {
                found = book;
            }
        }
        return found;
    }

    // The folder named after the book's file ("Frank Herbert/Dune" for Dune.epub in it),
    // where another format or edition can join it; null when its files are loose.
    private static string OwnFolder(UploadMatchBookData book)
    {
        string folder = null;
        foreach (UploadMatchFileData file in UsedFiles(book))
        {
            string candidate = FolderOf(file.RelativePath);
            if (folder == null && BookGrouper.MatchFolder(candidate, FileName(file.RelativePath), out _))
            {
                folder = candidate;
            }
        }
        return folder;
    }

    // Among a folder's files that fit, the book holding most of them (the oldest on a tie).
    private UploadMatchBookData Owner(List<UploadMatchFileData> inFolder, Predicate<UploadMatchFileData> fits)
    {
        Dictionary<long, int> counts = new Dictionary<long, int>();
        foreach (UploadMatchFileData file in inFolder)
        {
            if (file.FileId != 0 && fits(file))
            {
                counts[file.BookId] = counts.GetValueOrDefault(file.BookId) + 1;
            }
        }
        long? owner = null;
        foreach (KeyValuePair<long, int> count in counts)
        {
            if (owner == null || count.Value > counts[owner.Value] || (count.Value == counts[owner.Value] && count.Key < owner.Value))
            {
                owner = count.Key;
            }
        }
        return owner == null ? null : _matches.GetBook(owner.Value);
    }

    private ComicInfoNames ComicInfoOf(LibraryData library, string relativePath)
    {
        ComicInfoNames names;
        try
        {
            names = _imports.ReadComicInfo(library, relativePath);
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
        {
            names = null;
        }
        return names;
    }

    // Whether the path reads back as what the fields said. A name without a number is all
    // title to the convention, so there only ComicInfo can add one.
    private static bool Agrees(ComicName name, UploadFields fields, string edition, bool marked)
    {
        bool agrees;
        if (fields.Kind == UploadComicKind.None)
        {
            agrees = !marked;
        }
        else
        {
            double number = double.Parse(fields.Number, System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture);
            agrees = fields.Kind switch
            {
                UploadComicKind.Chapter => name.VolumeNumber == null && name.ChapterNumber == number,
                UploadComicKind.Issue => name.VolumeKind == VolumeKind.Issue && name.VolumeNumber == number && name.ChapterNumber == null,
                _ => name.VolumeKind == VolumeKind.Volume && name.VolumeNumber == number && name.ChapterNumber == null,
            };
            agrees = agrees && string.Equals(name.Edition, edition ?? FileClassifier.StandardEdition, StringComparison.OrdinalIgnoreCase);
        }
        return agrees;
    }

    // "volume 3", "issue 5", "chapter 12", "volume 1, chapter 5".
    private static string What(ComicName name)
    {
        string volume = name.VolumeNumber == null
            ? null
            : $"{(name.VolumeKind == VolumeKind.Issue ? "issue" : "volume")} {UploadNaming.NumberText(name.VolumeNumber.Value)}";
        string chapter = name.ChapterNumber == null ? null : $"chapter {UploadNaming.NumberText(name.ChapterNumber.Value)}";
        return volume != null && chapter != null ? $"{volume}, {chapter}" : volume ?? chapter;
    }

    private static UploadPlan Add(string code, string title, string detail)
    {
        return new UploadPlan { Outcome = UploadOutcome.Add, Code = code, Title = title, Detail = detail };
    }

    private static UploadPlan Ask(string code, string title, string detail)
    {
        return new UploadPlan { Outcome = UploadOutcome.Ask, Code = code, Title = title, Detail = detail };
    }

    // The book's files that an edition uses (a stored file nothing uses has no file row).
    private static List<UploadMatchFileData> UsedFiles(UploadMatchBookData book)
    {
        return book.Files.FindAll(file => file.FileId != 0);
    }

    private static string SeriesOf(string folderName)
    {
        return folderName.Replace('_', ' ').Trim();
    }

    private static string FileName(string relativePath)
    {
        return relativePath.Substring(relativePath.LastIndexOf('/') + 1);
    }

    private static string FolderOf(string relativePath)
    {
        int slash = relativePath.LastIndexOf('/');
        return slash < 0 ? "" : relativePath.Substring(0, slash);
    }

    private static string FormatName(FileFormat format)
    {
        return format.ToString().ToUpperInvariant();
    }

    private static string WithArticle(FileFormat format)
    {
        return (format == FileFormat.Epub || format == FileFormat.Azw3 ? "an " : "a ") + FormatName(format);
    }

    // "an EPUB", "an EPUB and a PDF", "an EPUB, a MOBI and a PDF".
    private static string FormatList(List<UploadMatchFileData> files)
    {
        List<string> names = new List<string>();
        foreach (UploadMatchFileData file in files)
        {
            AddDistinct(names, WithArticle(file.Format));
        }
        return names.Count == 1 ? names[0] : string.Join(", ", names.GetRange(0, names.Count - 1)) + " and " + names[^1];
    }

    private static void AddDistinct(List<string> list, string value)
    {
        if (!list.Exists(v => string.Equals(v, value, StringComparison.OrdinalIgnoreCase)))
        {
            list.Add(value);
        }
    }

    private static string Clean(string value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    private static bool TooLong(string value, int max)
    {
        return value != null && value.Length > max;
    }
}
