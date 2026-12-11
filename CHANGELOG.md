# Changelog

What changed in each release of Armaria, newest first.

<!--
Each release has a section headed "## <version>", optionally followed by " - <date>"
(e.g. "## 1.2.0 - 2027-03-01"). The release workflow publishes the text under the heading
that matches <Version> in src/Directory.Build.props as that release's notes, and won't
release a version that has no section here: write it in the commit that bumps the version.
-->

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
