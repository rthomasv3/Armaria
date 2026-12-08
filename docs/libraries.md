# Libraries

A library is a folder and a type, **Books** or **Comics**. The type decides which files it
takes and how they're named. You can have as many libraries as you like (books on one
share, comics on another, manga in a library of its own), but they can't overlap.

Armaria never changes, moves or deletes the files in a library. Everything it learns goes
in its own database, and editing a book in the app doesn't touch its files.

The naming rules below are strict, on purpose: Armaria doesn't guess at names that don't
follow them. A file that's named wrong is either a book of its own (Books) or listed in
**Settings → Logs** with the reason (Comics), and renaming it puts it right on the next
scan.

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
  Short Stories/
    The Machine Stops.epub
    The Star.pdf
  Neuromancer.epub
```

- **A file named exactly like its folder is that book:** `Dune/Dune.epub`.
- **The same name in other formats** is the same book in another format: `Dune.azw3` next
  to `Dune.epub`. The app opens the format you last read, or EPUB, AZW3, MOBI, PDF in that
  order when you haven't read it yet. Every format is listed on the book's page.
- **`<folder> - <name>` is an edition** of the book: `Dune - Collector's Edition.epub` is
  the edition "Collector's Edition", and the file named just `Dune` is the **Standard**
  edition. Editions are kept apart, each with its own reading progress, and the book shows
  them as a choice.
- **Any other file is a book of its own.** In `Short Stories/` above, each file is a
  separate book, and so is `Neuromancer.epub` directly in the library's folder. So is
  `Dune/Dune Messiah.epub`: it doesn't match the folder's name, and it isn't
  `Dune - ...`.
- **The folders above a book's folder don't matter.** `Frank Herbert/Dune/` and plain
  `Dune/` work the same; author folders are only for you.
- Names are matched ignoring case.

**The book's details come from the file**, not its name: the title, authors, series,
description, cover and so on that are stored inside the EPUB, AZW3, MOBI or PDF. The folder
or file name is only used as the title when the file has none.

## Comics libraries

**Formats:** CBZ (pages in JPEG, PNG, WebP or GIF) and PDF. CBR and CB7 aren't supported:
convert them to CBZ.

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
  are one book in two formats. Two files with the same number but differently spelled
  markers (`Berserk v01.cbz` and `Berserk Vol 1.cbz`) are also one book: rename or remove
  one.

### Folders

At most four levels, with the series folder directly in the library's folder:

| Path | Meaning |
|---|---|
| `Series/file` | the series' Standard edition |
| `Series/Edition/file` | another edition of the whole series, such as `Berserk/Deluxe/` |
| `Series/Vol 01/file` | a volume folder: the files in it are volume 1 (usually its chapters) |
| `Series/Edition/Vol 01/file` | both |
| `file` | a file directly in the library's folder (below) |

- **A subfolder named like a volume** (`Vol 01`, `Vol. 01`, `Volume 1`, `v01`,
  `One Piece v01`) is a volume folder. Any other subfolder name is a series edition.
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
- **One-shots:** `Watchmen.cbz` on its own is a series of one, and its tile opens the book
  directly. To keep two printings of a one-shot, use folders: `Watchmen/Watchmen.cbz` and
  `Watchmen/Absolute/Watchmen.cbz`.

### Specials

A file with no number in its name (and none in its ComicInfo) is a **Special**: it's
listed after the numbered books on the series page, sorted by title. In a name with no
number, ` - ` is just part of the title: `Berserk - Prototype.cbz` is a Special called
"Berserk - Prototype". Setting a number on it in the app moves it into the main order.

### ComicInfo

Armaria reads the `ComicInfo.xml` inside a CBZ (the format ComicRack, ComicTagger and
Mylar write) for the title, summary, year, writer, artists, publisher, genres and tags,
and language. **`Manga` set to `YesAndRightToLeft` makes the volume read right to left.**

ComicInfo's `Volume` and `Number` are only used when the file name and folders have no
number at all, because tagging tools put the volume in `Number` as often as the chapter.
The name always wins.

Comics are never looked up online.

## Where details come from

**Books:** first from the file. Then, for books with an ISBN, Armaria looks the edition up
on [Open Library](https://openlibrary.org) in the background and **fills in only what's
missing**: description, genres, tags, publisher, year, page count, and the cover if the
file has none. It never changes the title, authors or series, and once a book has been
found (or not found) it isn't looked up again on its own. Books without an ISBN (most PDFs
and many homemade EPUBs) keep what's in the file. For those, or to correct a wrong match,
use **Identify** on the book's page: it searches Open Library and takes the title,
description, genres and edition details from the match you pick (authors, series and tags
are only filled in when the book has none).

On a book's page you can also **Edit metadata**, **Change cover** (the file's own, Open
Library's, or an image you upload) and **Refresh metadata**. None of these touch the file.

Subjects become genres when they're in Armaria's genre list (Fantasy, Science Fiction,
Mystery, Romance, Classics and so on, including common spellings like "Sci-Fi"), and tags
otherwise.

**Comics:** from ComicInfo, or the file name when there's none. They can be edited in the
app too.

## What happens when files change

- **Moved or renamed:** a file is recognized by its content, so a move keeps the book and
  its reading progress. Rename freely to fix grouping.
- **Removed:** the book is hidden, and forgotten after 7 days unless the file comes back.
  If a library's whole folder can't be reached (a share that's offline or not mounted),
  nothing is marked missing.
- **Changed in place** (same path, new contents): it's the same book, with the same
  progress.
- **Copied:** a copy at another path is a separate book.

## Files that aren't imported

These are listed in **Settings → Logs** with the reason, when they're first found and
again whenever they change:

- **DRM:** EPUBs with Adobe or Apple DRM, encrypted MOBI and AZW3. Font obfuscation, which
  many DRM-free EPUBs use, is fine.
- **PDFs that need a password to open.** PDFs that only restrict printing or copying open
  normally.
- **Formats Armaria doesn't read:** old Kindle AZW, KFX, DjVu, FB2, LIT, CBR, CB7.
- **Files in the wrong type of library:** a CBZ in a Books library, or an EPUB, AZW3 or
  MOBI in a Comics library.
- **Damaged files,** and files still being copied: those import on a later scan, once
  they've stopped changing.

Files and folders whose names start with `.` (`.DS_Store`, `.caltrash`) are skipped, and
other files (`cover.jpg`, `metadata.opf`, `.nfo`, `.txt`) are ignored without a message.
