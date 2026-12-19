# Libraries

A library is a folder and a type, **Books** or **Comics**. The type decides which files it
takes and how they're named. You can have as many libraries as you like (books on one
share, comics on another, manga in a library of its own), but they can't overlap.

Armaria never changes, moves or deletes the files in a library. The only thing it writes
there is a file you upload from the app (see [Uploading](#uploading)). Everything it learns
goes in its own database, and editing a book in the app doesn't touch its files.

The naming rules below are strict, on purpose: Armaria doesn't guess at names that don't
follow them. What happens to a file that doesn't follow them depends on the library:

- **In a Books library** it's still imported, as a book of its own.
- **In a Comics library** it's still imported, but not where you meant: as a Special, or
  in an edition you didn't intend.
- **Only comics in folders nested too deep are skipped.** Those are listed in
  **Settings → Logs**.

Renaming puts it right on the next scan.

## Books libraries

**Formats:** EPUB, AZW3, MOBI and PDF.

**One folder per book, with the files named like the folder:**

```
Books/
  Frank Herbert/
    Dune/
      Dune.epub
      Dune.azw3
      Dune - Collector's Edition.epub
    Dune Messiah/
      Dune Messiah.epub
```

- **A file named exactly like its folder is that book:** `Dune/Dune.epub`.
- **The same name in other formats** is the same book in another format: `Dune.azw3` next
  to `Dune.epub`. The app opens the format you last read, or EPUB, AZW3, MOBI, PDF in that
  order when you haven't read it yet. Every format is listed on the book's page.
- **`<folder> - <name>` is an edition** of the book: `Dune - Collector's Edition.epub` is
  the edition "Collector's Edition", and the file named just `Dune` is the **Standard**
  edition. Editions are kept apart, each with its own reading progress, and the book shows
  them as a choice.
- **The folders above a book's folder don't matter.** `Frank Herbert/Dune/` and plain
  `Dune/` work the same; author folders are only for you.
- Names are matched ignoring case.

**The book's details come from the file**, not its name: the title, authors, series,
description, cover and so on that are stored inside it. The file's name is only used as the
title when the file has none.

- An EPUB can hold all of these. A MOBI or AZW3 has no series.
- A PDF gives only its title, author and page count. Armaria never takes a cover or an
  ISBN from a PDF, so a PDF has no cover until you choose one with **Change cover** or
  **Identify**.
- When a book has several files, its title, authors, series and description come from a
  single file, the first one Armaria imported. When the files are found together, that's
  the Standard edition's, and its EPUB if it has one.

### Files that aren't in a book's folder

A file that isn't named like its folder (or `<folder> - <name>`) is still imported, as a
book of its own. That covers a file directly in the library's folder
(`Books/Neuromancer.epub`), a folder of loose files (`Short Stories/The Star.epub`) and a
differently named file in a book's folder (`Dune/Dune Messiah.epub`). It works, but nothing
is grouped:

- **Formats aren't joined.** `Short Stories/The Star.epub` and `Short Stories/The Star.pdf`
  are two books, each with one format.
- **Editions aren't recognized.** `Short Stories/The Star - Illustrated.epub` is a third
  book, not an edition of The Star.
- **`<folder> - <name>` is an edition whatever the folder is.** In an author folder,
  `Frank Herbert/Frank Herbert - Dune.epub` and
  `Frank Herbert/Frank Herbert - Dune Messiah.epub` become one book with two editions,
  "Dune" and "Dune Messiah". Give each book its own folder instead.

Moving such a file into a folder of its own later keeps the book and your place in it.
Until then, **Add a file** in the app is refused for it, because no other file can join it.

**Calibre libraries.** A Calibre library's folder can be used as a Books library as it is.
Calibre names a book's folder `Title (123)` and its files `Title - Author`, so every file
is a book of its own, and a book kept in two formats shows as two books. Armaria reads the
details and cover inside each file. Calibre's own `metadata.opf` and `cover.jpg` are
ignored, and so are its `.caltrash` and `.calnotes` folders.

## Comics libraries

**Formats:** CBZ and EPUB (pages in JPEG, PNG, WebP or GIF) and PDF. An EPUB has to be a
comic (see [EPUB comics](#epub-comics)). CBR and CB7 aren't supported: convert them to CBZ.

**A folder is a series, and each file in it is one volume, chapter or issue:**

```
Comics/
  One Piece/
    One Piece v01.cbz
    One Piece v02.cbz
  Berserk/
    Berserk v01.cbz
    Berserk v01 - Color.cbz
    Deluxe/
      Berserk Deluxe v01.cbz
  Batman/
    Batman #001.cbz
    Batman #002.cbz
  Watchmen.cbz
```

### The number is in the file name

The text before the number marker is, by convention, the series name. Names are matched
ignoring case.

| Name | Read as |
|---|---|
| `Berserk v01`, `Berserk Vol 01`, `Vol. 01`, `Volume 01` | volume 1 |
| `One Piece ch001`, `Ch. 001`, `Chapter 001`, `c001` | chapter 1 |
| `One Piece v01 ch001` | volume 1, chapter 1 |
| `Batman #001` | issue 1 |
| `v000`, `v10.5`, `ch10.5`, `#0` | zero, decimals and leading zeros all work |
| `Berserk v01 - Color` | volume 1, edition "Color" |
| no marker | a Special (see below) |

- **Every number needs a marker,** and the marker must start a word and end the name (or
  come just before ` - Edition`). `Batman 001.cbz`, `Akirav01.cbz` and
  `Berserk v01 (2003).cbz` have no number. This is so series names that end in digits
  (`Gundam 0079`) and years are never read as volumes.
- **` - <name>` after the number is always an edition,** so chapter titles can't go in file
  names: `One Piece ch001 - Romance Dawn.cbz` would make an edition called "Romance Dawn".
  Titles come from the file's ComicInfo (below).
- **Underscores count as spaces** anywhere in the path (`One_Piece_v01.cbz`), but dots
  don't: `Dr.Stone.v01.cbz` has no marker.
- Files with the same name in different formats (`Berserk v01.cbz` and `Berserk v01.pdf`)
  are one book in two formats. Reading opens the CBZ when there is one, then the EPUB, then
  the PDF. Two files with the same number but differently spelled markers
  (`Berserk v01.cbz` and `Berserk Vol 1.cbz`) are also one book: rename or remove one.

### Folders

At most four levels, with the series folder directly in the library's folder:

| Path | Meaning |
|---|---|
| `Series/file` | the series' Standard edition |
| `Series/Edition/file` | another edition of the whole series, such as `Berserk/Deluxe/` |
| `Series/Vol 01/file` | a volume folder: the chapters of volume 1 |
| `Series/Edition/Vol 01/file` | both |
| `file` | a file directly in the library's folder (below) |

- **A subfolder named like a volume** (`Vol 01`, `Vol. 01`, `Volume 1`, `v01`,
  `One Piece v01`) is a volume folder. A file in it gets that volume number unless its own
  name has a volume or issue number, which wins. Give every file in it a chapter number:
  files with no number at all are each taken for the volume itself, and become one book
  with several files.
- **Any other subfolder name is a series edition,** whatever you meant by it:
  `Series/Extras/` and `Series/Chapter 1/` are editions called "Extras" and "Chapter 1".
- **Nothing goes above the series folder.** In `Marvel/X-Men/X-Men #001.cbz` the series is
  "Marvel" and "X-Men" is an edition of it. For a publisher level, make a library per
  publisher.
- **Series editions** are different printings of a whole series that don't line up volume
  for volume (Standard vs. Deluxe). Each has its own volumes and reading progress. Files
  directly in the series folder are the **Standard** edition; a `Standard/` subfolder
  means the same.
- **Anything deeper, or another folder where only a volume folder can go**
  (`Series/Vol 01/Extras/file`), doesn't follow the rules. It's skipped and listed in
  **Settings → Logs**.
- **A file directly in the library's folder** is a series of its own, named from its
  ComicInfo `Series`, else the text before its number, else the whole file name. Files
  whose series names come out the same are one series, wherever they are: loose
  `Akira v01.cbz` and `Akira v02.cbz` are the series "Akira", and they join an `Akira/`
  folder if there is one.
- **One-shots:** `Watchmen.cbz` on its own is a series of one, and its tile opens the
  book's page instead of a series page. To keep two printings of a one-shot, use folders:
  `Watchmen/Watchmen.cbz` and `Watchmen/Absolute/Watchmen.cbz` are a series with two
  editions.

### Specials

A file with no number in its name, its volume folder or its ComicInfo is a **Special**: it's
listed after the numbered books on the series page, sorted by title. In a name with no
number, ` - ` is just part of the title: `Berserk - Prototype.cbz` is a Special called
"Berserk - Prototype". Setting a number on it in the app moves it into the main order.

### ComicInfo

Armaria reads the `ComicInfo.xml` inside a CBZ (the format ComicRack, ComicTagger and
Mylar write) for the title, summary, year, writer, artists, publisher, genres and tags,
and language. **`Manga` set to `YesAndRightToLeft` makes the volume read right to left.**

ComicInfo's `Volume` and `Number` are only used when the file name and folders have no
number at all, because tagging tools put the volume in `Number` as often as the chapter.
`Volume` is then the volume and `Number` the chapter. The name always wins.

Comics aren't looked up online automatically, but you can use **Identify** on one (see
[Where details come from](#where-details-come-from)).

### EPUB comics

Some stores sell comics and manga as EPUBs without DRM. A Comics library takes an EPUB
that is a comic all the way through: **every page is one picture and nothing else.** It
then reads like a CBZ, a page at a time in the comic reader.

- **Name it like any other volume.** A store's file name rarely follows the rules above, so
  rename the file and put it in its series folder (`One Piece/One Piece v01.epub`), or add
  it with **Upload**, which names it for you. The series and the number come from the
  folder and the file name, as for every comic: a series or volume written inside the EPUB
  isn't used.
- **Its details come from the EPUB:** the title, the people credited, the description,
  publisher, year, ISBN, subjects and cover. An EPUB that says it reads right to left reads
  right to left.
- **An EPUB that isn't a comic is refused,** with the page that gave it away in
  **Settings → Logs**: a page of text, or a page with more than one picture. Novels, and
  light novels with their illustrations, belong in a Books library.
- **It stays an EPUB** when it's downloaded, and on an e-reader (see
  [E-readers](e-readers.md#comics)).

## Where details come from

**Books:** first from the file. Then, for books with an ISBN, Armaria looks the edition up
on [Open Library](https://openlibrary.org) in the background and **fills in only what's
missing**: description, genres, tags, publisher, year, page count, and the cover if the
file has none. It never changes the title, authors or series, and once a book has been
found (or not found) it isn't looked up again on its own. Books without an ISBN (every
PDF, and many homemade EPUBs) keep what's in the file. For those, or to correct a wrong match,
use **Identify** on the book's page: it searches Open Library and takes the title,
description, genres and edition details from the match you pick (authors, series and tags
are only filled in when the book has none).

From a book's page or its ⋮ menu you can also edit its details, **Change cover** (the
file's own, Open Library's, or an image you upload) and **Refresh metadata**, which fetches
the book's Open Library record again. None of these touch the file.

A file's subjects become genres when they're in Armaria's genre list (Fantasy, Science
Fiction, Mystery, Romance, Classics and so on, including common spellings like "Sci-Fi")
or match a genre you already have, and tags otherwise.

**Comics:** from ComicInfo, or the file name when there's none; an EPUB comic's come from
the EPUB itself. Armaria doesn't look comics up on its own, but **Identify**, **Edit
metadata**, **Change cover** and **Refresh metadata** work on a volume the same way they do
on a book. Open Library has some comics, so Identify is worth a try.

## Uploading

Books and comics can also be added from the app, one file at a time, up to 1 GB each. Who
can upload is in [Users](users.md#uploading).

- **Upload** on a library's page adds a file to that library.
- **Add a file** on a book's page adds another format or edition of that book.

Armaria reads the file and shows what it found, to correct if needed: the title and authors
of a book, the series and number of a comic. It then names the file by the rules above and
puts it in the library's folder, making the folders it needs:
`Frank Herbert/Dune/Dune.epub`, `One Piece/One Piece v03.cbz`. You see the path before
anything is added.

- **A book that's already in the library:** the file joins it as another format, or as
  another edition when you give it an edition name.
- **The same file twice:** a file that's already in the library isn't added again.
- **Files Armaria can't read** (see [Files that aren't imported](#files-that-arent-imported))
  are refused, with the reason.
- **Add a file needs a book in a folder of its own.** For a book whose file is loose, move
  the file into a folder named like it and scan the library first. **Upload** on the
  library's page adds a file with the same title as a separate book.

The library's folder:

- **It has to be writable.** A library mounted read-only can't take uploads: see
  [Install](install.md).
- **`.armaria-uploads`** is a folder Armaria makes in the library's folder to hold a file
  while it's being uploaded. It clears it itself, and it never counts as part of the
  library.
- **An empty folder is refused** while the library has books, because its share is probably
  not mounted. A new library's empty folder takes uploads.

## What happens when files change

- **Moved or renamed:** a file is recognized by its content, so the book and your place in
  it are kept as long as the file is still the same edition of the same book. Renaming a
  book's folder and files together, moving the folder elsewhere in the library, renaming a
  comic series or giving a volume another number all keep it.
- **Renamed to mean something else:** a file's name says which book and edition it is, so
  a new name that says something different starts unread:
  - `Dune.mobi` renamed to `Dune - Kindle.mobi` becomes the "Kindle" edition.
  - Renaming an edition makes a new one: after `Dune - Deluxe.epub` becomes
    `Dune - Illustrated.epub`, the place you had in "Deluxe" is gone.
  - A file moved out of its book's folder is a book of its own.
  - When two separate books are put in one folder as formats of the same book, the one
    Armaria added first is kept. The other file joins it, and the place you had in the
    other book is gone.
- **Removed:** a book with no files left is hidden, and forgotten after 7 days unless a
  file comes back. A book that has lost one of several files stays, with that file shown
  as "Missing from disk". If a library's whole folder can't be reached or is empty (a
  share that's offline or not mounted), nothing is marked missing. When the folder is meant
  to be empty, use **Force scan** in the library's menu in **Settings → Libraries**: its
  books are then marked missing like any removed book. Forced by mistake on a share that's
  away, they come back on the first scan after the share returns. A folder that isn't there
  at all is still skipped.
- **Changed in place** (same path, new contents): it's the same book, with the same
  progress. Its details aren't read again, so re-tagging a file in Calibre or ComicTagger
  doesn't change what Armaria shows. Use **Edit metadata** for that.
- **Copied:** a copy is a file of its own, placed by its name like any other. Usually
  that's a separate book, but `Dune/Dune - Copy.epub` is an edition called "Copy".

## Files that aren't imported

These are listed in **Settings → Logs** with the reason, when they're first found, again
whenever they change, and once more each time the server starts:

- **DRM:** EPUBs with Adobe or Apple DRM, encrypted MOBI and AZW3. Font obfuscation, which
  many DRM-free EPUBs use, is fine.
- **PDFs that need a password to open.** PDFs that only restrict printing or copying open
  normally.
- **Formats Armaria doesn't read:** CBR and CB7 in any library, and old Kindle AZW, KFX,
  DjVu, FB2 and LIT in a Books library. A Comics library ignores those five without a
  message.
- **Comics it can't show:** a CBZ or an EPUB comic with any page in AVIF, HEIC, JPEG XL,
  BMP or TIFF, or a CBZ with pages behind a zip password.
- **EPUBs that aren't comics, in a Comics library:** one with a page of text, a page with
  more than one picture, or a picture that isn't in the file. The reason names the page.
- **Files in the wrong type of library:** a CBZ in a Books library, or an AZW3 or MOBI in
  a Comics library.
- **Damaged files,** and files still being copied: those import on a later scan, once
  they've stopped changing.

Files and folders whose names start with `.` (`.DS_Store`, `.caltrash`) are skipped, and
other files (`cover.jpg`, `metadata.opf`, `.nfo`, `.txt`) are ignored without a message.
Folders that are symbolic links aren't followed.
