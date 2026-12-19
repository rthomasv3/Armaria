# Armaria

Your ebooks and comics, on your own server.

Armaria turns your folders of books into a library you can reach from any device. Read in your browser, or install the app (PWA) on your phone or computer.

E-readers and reading apps can browse and download your books over OPDS. Your place syncs across devices, including KOReader and other apps that support its progress sync.

> An *armarium* (plural *armaria*) was a closed, labeled cupboard for storing books, used from antiquity through the Middle Ages.

![Armaria on a computer and a phone: the home page, with Dracula last read on a Kobo, and a book open on the phone](docs/screenshots/overview.webp)

![The Comics library on a computer, with a comic open on a tablet in front of it](docs/screenshots/comics.webp)

## What makes it different

- **Read offline without an app store.** Download books to your phone or computer from the web app. Your place, statuses and bookmarks are sent when you're back online.
- **Your exact place, on your e-reader too.** KOReader and the web app sync to the same spot in the chapter, in both directions.
- **Books by title, comics by series.** A book can have several formats and editions, each edition with its own progress. Comics are series of volumes, chapters or issues, and manga can read right to left.
- **A dictionary that's yours too.** Look up a word as you read, and the definition comes from an English dictionary built into the server. No third-party service is involved.
- **Light to run.** One small container with its database built in, so there's no database server to set up.

## Features

**Formats**

- Books: EPUB, AZW3, MOBI and PDF.
- Comics and manga: CBZ, EPUB and PDF.
- Not read: CBR, CB7, and files with DRM.

**Reading**

- Books: four themes, eleven fonts (two made for dyslexia), text size, spacing and margins, pages or scrolling, and a warm tint for the evening.
- Contents, bookmarks, search inside the book, a dictionary, and the time left in the chapter.
- Comics: one page or two side by side, right to left for manga, zoom, and continuous scrolling for webtoons.
- PDFs: fitted pages or scrolling, zoom, search, and dark pages.

**Your library**

- A home page with what you're reading, the next book in a series and what's new. Browse by series, author or genre, and search everything.
- Details and covers come from the files, and for books the gaps are filled in from Open Library. Anything can be corrected in the app.
- New files are picked up on their own. Armaria never changes, moves or deletes your files.
- Upload books and comics from the app. Armaria names them and puts them in the library's folder.

**Devices and e-readers**

- Runs in the browser, and installs as an app on phones and computers.
- Download books to read offline. Your place is sent when you're back online.
- An OPDS catalog for e-readers and reading apps, with comics streamed page by page.
- Progress sync with KOReader, and a small plugin that sends Finished and other statuses.

**Multiple users**

- Each user signs in with their own account and keeps their own reading progress, bookmarks and statuses.
- Admins add users, choose which libraries each one sees, and decide who can upload.

## Quick start

You need Docker or Podman. The image runs on 64-bit Intel/AMD and ARM.

These steps get Armaria running on your home network, where you can read in any browser. Installing the app on a phone and reading offline also need HTTPS, a separate step covered in [HTTPS](docs/https.md).

1. **Put your books and comics in separate folders**, laid out like this (if you only have one kind, you only need that folder):

   ```
   library/
     Books/
       Frank Herbert/
         Dune/
           Dune.epub
     Comics/
       One Piece/
         One Piece v01.cbz
         One Piece v02.cbz
   ```

   This layout is what lets Armaria group a book's formats and editions, and put comics in order: each book gets a folder with the file named like it, and each comic series gets a folder with a volume (`v01`), chapter (`ch001`) or issue (`#001`) number in every file name. The full rules are in [Libraries](docs/libraries.md).

   **You can start with your books as they are.** Book files that aren't arranged this way are still imported, each as a book of its own, with its details read from inside the file. That includes a Calibre library, where a book kept in two formats shows up as two books.

2. Save [`compose.yaml`](compose.yaml) next to the `library` folder and start it:

   ```sh
   docker compose up -d
   ```

   On Fedora, RHEL or with Podman, the compose file needs two small changes first: see [Install](docs/install.md#fedora-rhel-and-podman).

3. Get the setup code from the log:

   ```sh
   docker compose logs armaria | grep "setup code"
   ```

4. Open `http://<your server>:8080`, enter the setup code and create your admin account.
5. In **Settings → Libraries**, add a Books library at `/library/Books` and a Comics library at `/library/Comics`.

## Documentation

- [Install](docs/install.md): the compose file, where your data and books go, every setting, and a fuller example with a NAS.
- [HTTPS](docs/https.md): what a reverse proxy has to do, with Caddy, nginx, Cloudflare Tunnel and Tailscale. Needed for the phone app and offline reading.
- [Phones and offline reading](docs/phones-and-offline.md): installing the app, downloading books, and what works without a connection.
- [Libraries](docs/libraries.md): how to name and organize books and comics, and where their details come from.
- [Users](docs/users.md): adding people, admins and users, uploading, and which libraries each user sees.
- [E-readers](docs/e-readers.md): the OPDS catalog, progress sync with KOReader, and the status plugin.
- [Backups and upgrades](docs/backups-and-upgrades.md): what to back up, how to restore, and which image tag to follow.

## Releases

What changed in each version is on the [releases page](https://github.com/rthomasv3/Armaria/releases) and in [CHANGELOG.md](CHANGELOG.md).

## Problems and questions

Found a bug, or stuck setting it up? Open an [issue](https://github.com/rthomasv3/Armaria/issues).

## License

Armaria is free and open source under the [MIT License](LICENSE.txt). The licenses of the software and fonts it includes are in [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).
