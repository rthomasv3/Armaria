# Changelog

What changed in each release of Armaria, newest first.

<!--
Each release has a section headed "## <version>", optionally followed by " - <date>"
(e.g. "## 1.2.0 - 2027-03-01"). The release workflow publishes the text under the heading
that matches <Version> in src/Directory.Build.props as that release's notes, and won't
release a version that has no section here: write it in the commit that bumps the version.
-->

## 1.2.1 - 2026-12-19

- **EPUB comics:** Comics libraries take EPUB comics and manga, such as the DRM-free
  volumes some stores sell. They read in the comic reader like a CBZ, with page streaming,
  offline reading and e-reader sync by page. Name the file as you would a CBZ, such as
  `Series v01.epub`. An EPUB with text pages is still a book and belongs in a Books
  library.
- **Errors in the log:** errors in the web app are written to the server's log, so they
  show in **Settings → Logs** with the user, device, page and stack. Before, they were only
  in the browser's console.
- **Kobo Wi-Fi:** a KOReader patch for Kobos whose Wi-Fi network is saved only in KOReader,
  where turning Wi-Fi on failed the first time and automatic sync couldn't connect by
  itself. See "Wi-Fi on a Kobo fails the first time" in the E-readers guide.
- **Loading:** Home no longer shows row headings that may turn out wrong while it loads,
  and an author's or series' page keeps its books in place when its title arrives.
- **Fixed:** with the page-turn animation on, tapping the side of the page to turn it did
  nothing on some phones and tablets, depending on the width of the screen. Swiping worked.
- **Minor fixes and polish.**

**Upgrading:** nothing to do. The database isn't changed, so you can go back to 1.2.0.
There, EPUB comics are hidden as missing and, like any missing book, forgotten after 7
days. Within that time they come back with their reading places when you return to 1.2.1.

## 1.2.1-rc.1 - 2026-12-17

The first release candidate for 1.2.1, for testing before the release: Comics libraries
that take EPUB comics and manga, errors in the web app written to the server's log, a
KOReader patch for Kobos whose Wi-Fi fails on the first try, a fix for taps that didn't
turn the page on some phones and tablets, and loading placeholders that keep the page
still. The full notes come with 1.2.1.

**Upgrading:** nothing to do. The database isn't changed, so you can go back to 1.2.0.

## 1.2.0 - 2026-12-15

- **Comics:** pages load more steadily. The page you open or jump to is fetched before the
  pages ahead, and the reader looks further ahead. Resizing pages and covers uses far less
  memory on the server.
- **Lost connections:** a PDF or comic page that couldn't load is tried again by itself,
  and the reader says "Can't reach the Armaria server" or "You're offline" while it waits.
  A download that loses the server pauses and carries on from where it stopped. A book
  being opened, a page or a download no longer waits indefinitely when the server stops
  answering part-way.
- **Downloads:** on a book's page, a download in progress shows as a bar with how far it
  has got, under the reading progress, with **Cancel download** as its own action.
- **Filter box:** the Filter box on a library's page ignores accents, as search does:
  "bronte" finds "Brontë".
- **Fixed:** after a library was removed and added again, new books could get the ids of
  the removed ones. A device with one of those books downloaded then showed a different
  book in its place, and reading done offline could be saved to the wrong book. An id is
  now never used twice.
- **Fixed:** with Alignment on Left or Justified, the reader also moved text the book
  centres or right-aligns, such as scene breaks, dedications and title pages.
- **Fixed:** a PDF page could stay blank after a short loss of connection, until the book
  was reopened.
- **Fixed:** when an admin removed a library while one of its books was open, the reader
  carried on and the reading place was lost. It now closes with "This book isn't here".
- **Fixed:** two PDF pages side by side could show scrollbars when they nearly filled the
  screen.
- **Fixed:** on a comic series' page, **Mark as finished**, **Mark as unread** and **Start
  over** from a volume's menu didn't update the page until it was opened again.
- **Minor fixes and polish.**

**Upgrading:** the database is upgraded on the first start and 1.1.0 can't open it
afterwards. Back up `/data` first if you might want to go back.

## 1.2.0-rc.1 - 2026-12-15

The first release candidate for 1.2.0, for testing its fixes before the release: comic pages
that load more steadily, PDF and comic pages and downloads that recover by themselves when
the connection drops, a library Filter box that ignores accents, and book ids that are
never used twice. The full notes come with 1.2.0.

**Upgrading:** the database is upgraded on the first start and 1.1.0 can't open it
afterwards. Back up `/data` first if you might want to go back.

## 1.1.0 - 2026-12-11

- **Uploads:** add books and comics from the web app, from a library's page or a book's
  page. Armaria names and places the file by its own naming rules. Admins can always
  upload; other users need **Can upload** turned on in **Settings → Users**.
- **Library access:** admins choose which libraries each user sees, in **Settings →
  Users**. A hidden library doesn't exist for that user in the app, search, the OPDS
  catalog or KOReader sync.
- **Launch screen:** the installed app on iPhone and iPad shows a launch screen, light or
  dark with the device. An app installed before 1.1.0 gets it after being removed from the
  home screen and added again.
- **Start-up:** the app opens faster, and no longer waits indefinitely on a slow or
  unresponsive server.
- **Force scan:** scans a library even when its folder is empty, from the library's menu in
  **Settings → Libraries**.
- **Fixed:** a downloaded book could open offline at an older place than where reading
  online had got to.
- **Minor fixes and polish.**

**Upgrading:** the database is upgraded on the first start and 1.0.0 can't open it
afterwards. Back up `/data` first if you might want to go back.

## 1.1.0-rc.2 - 2026-12-11

The second release candidate for 1.1.0: fixes for the issues found while testing rc.1. The
full notes come with 1.1.0.

## 1.1.0-rc.1 - 2026-12-10

The first release candidate for 1.1.0, for testing what's new before the release: uploading
books and comics from the app, choosing which libraries each user sees, and a launch screen
for the installed app on iPhone and iPad. The full notes come with 1.1.0.

## 1.0.0 - 2026-12-09

The first release of Armaria: your ebooks and comics, on your own server.

- **Formats:** books in EPUB, AZW3, MOBI and PDF, and comics and manga in CBZ and PDF.
- **Reading:** read in the browser, or install the app on a phone or computer. Books have
  themes, fonts, bookmarks, search and a built-in English dictionary. Comics have single
  and double pages, right to left for manga, and scrolling for webtoons.
- **Offline:** download books to read without a connection. Your place, statuses and
  bookmarks are sent when you're back online.
- **E-readers:** an OPDS catalog for e-readers and reading apps, progress sync with
  KOReader to the same spot in the chapter, and a KOReader plugin that sends statuses
  (`armaria.koplugin.zip`, attached to this release).
- **Your library:** books by title, with their formats and editions together, and comics
  by series. Details and covers come from the files, and for books the gaps are filled in
  from Open Library. New files are picked up on their own, and Armaria never changes,
  moves or deletes your files.
- **Users:** everyone has their own account, progress, bookmarks and statuses, and shares
  the same libraries.
- **Running it:** one container with its database built in, for 64-bit Intel/AMD and ARM,
  on Docker Hub (`rthomasv3/armaria`) and GitHub (`ghcr.io/rthomasv3/armaria`).

To get started, see the [quick start](https://github.com/rthomasv3/Armaria#quick-start).

## 1.0.0-rc.2 - 2026-12-09

The second release candidate for 1.0.0.

- The server checks GitHub once a day for a newer release of Armaria and tells admins in
  **Settings → About**. Setting `ARMARIA_UPDATE_CHECK` to `off` turns the check off.

## 1.0.0-rc.1 - 2026-12-09

The first release candidate for 1.0.0.
