# E-readers

Armaria works with e-readers through two standard features of
[KOReader](https://koreader.rocks), the free reading app that installs on Kobo (no
jailbreak needed), PocketBook, Android and jailbroken Kindles:

- **The OPDS catalog**: browse your libraries on the e-reader, download books, and stream
  comics page by page.
- **Progress sync**: your place moves between KOReader and Armaria's web app, in both
  directions.

Other reading apps that support OPDS (Moon+ Reader, Librera, Panels, Thorium, …) can use
the catalog too, and an app that supports KOReader's progress sync can sync with Armaria
the same way. This guide uses KOReader.

Your e-reader needs to reach the server's address. If you use Armaria away from home, that
means your HTTPS address (for example through a Cloudflare Tunnel or a reverse proxy; see
[HTTPS](https.md)).

## 1. Add the e-reader in Armaria

E-readers don't use your account password. Each one gets its own password, so you can
remove one without touching the others.

1. In Armaria, open **Settings → Devices** and choose **Add e-reader**.
2. Give it a name, such as "Kobo". The name shows in your devices list and beside your
   reading progress ("Last read yesterday on Kobo").
3. Armaria shows your **username**, a **password**, the **OPDS catalog** address and the
   **KOReader sync server** address, each with a Copy button. The addresses are the ones
   your browser is using, so do this with Armaria open at the address the e-reader will
   use: your HTTPS address, if you read away from home.

**The password is shown only once.** Keep the dialog open until the e-reader is set up. If
you lose it, choose **New password** in that e-reader's ⋮ menu: the old one stops working
at once, and your reading history stays.

Give each e-reader its own password. The catalog and sync both use the same one.

## 2. Add the catalog in KOReader

1. In KOReader's file browser, open the **Search** menu (🔍) → **OPDS catalog**.
2. Tap **+** to add a catalog and fill in:
   - **Catalog URL:** `https://your-server/opds`
   - **Username:** your Armaria username
   - **Password:** the e-reader's password
3. Tap the new catalog. You should see **Continue Reading** and one entry per library.
   Each library lists what was recently added, all its books (or series, for comics),
   authors and genres, and the catalog can be searched.

Opening a book shows its formats. Tap one to download it to the e-reader, and KOReader
offers to open it. Downloaded books then appear in KOReader's file browser like any other
book.

The catalog doesn't put your whole library on the e-reader. You download the books you
want. **The Sync option in KOReader's OPDS menu isn't progress sync:** it downloads every
new book from a catalog into a folder automatically. You don't need it.

## 3. Turn on progress sync in KOReader

With any book open:

1. Tap the top of the screen and open **Tools** (🔧) → **Progress sync**.
2. **Custom sync server:** `https://your-server/kosync`
3. **Register / Login:** enter your Armaria username and the e-reader's password, then tap
   **Login**. Don't use Register: Armaria doesn't create accounts from e-readers, and says
   so if you try.
4. Turn on **Automatically keep documents in sync**.

**Leave Document matching method on Binary** (the default). Armaria finds a book by its
exact file. Filename matching doesn't work, because a book you download can be named
differently on the e-reader.

### Automatic sync on a Kobo

On a Kobo, automatic sync only works when KOReader may turn Wi-Fi on by itself. In
KOReader's **Network** settings set:

- **Action when Wi-Fi is off:** Turn on
- **Action when done:** Turn off

Wi-Fi then comes on just long enough to sync, and goes off again.

If the Kobo's Wi-Fi network is saved only in KOReader, and not in the Kobo's own software,
KOReader can't connect by itself: see
[Wi-Fi on a Kobo fails the first time](#wi-fi-on-a-kobo-fails-the-first-time).

With automatic sync on, KOReader checks for a newer place when you open a book and sends
yours when you close it or the e-reader sleeps. You can also do it yourself in **Progress
sync**: **Push progress from this device now** and **Pull progress from other devices
now**.

## 4. Add the Armaria plugin (optional)

KOReader's progress sync sends your place, but not a book's status. Armaria's plugin adds
that:

- **Finished** in KOReader marks the book finished in Armaria, whether you mark it from
  the end-of-book pop-up, the book's status screen or the file browser.
- **Reading** on a finished book puts it back in progress in Armaria, at the place
  progress sync last sent (or unread, if it never sent one).
- **Reset** in KOReader's file browser makes the book unread in Armaria and forgets your
  place there too.

It uses the server and login you set up in step 3, so there's nothing else to set up.

1. Download [armaria.koplugin.zip](https://github.com/rthomasv3/Armaria/releases/latest/download/armaria.koplugin.zip)
   from the latest release and unzip it. You get an `armaria.koplugin` folder.
2. Connect the e-reader to a computer and copy that folder into KOReader's `plugins`
   folder:
   - **Kobo:** `.adds/koreader/plugins/` on the Kobo's drive. `.adds` is a hidden folder,
     so you may need to show hidden files.
   - **Android:** `koreader/plugins/` in the device's storage.
   - **PocketBook:** `applications/koreader/plugins/`.
   - **Kindle:** `koreader/plugins/`.
3. Eject the e-reader and restart KOReader.
4. Check it's there: **Tools** (🔧) → **Armaria status sync**.

Statuses you set with Wi-Fi off are sent when it's back on. **Armaria status sync → Send
now** sends them straight away, and shows how many are waiting. To update the plugin,
download the zip again and copy its `armaria.koplugin` folder over the old one.

## Comics

A CBZ or EPUB volume in the catalog offers two choices:

- **Stream:** pages are fetched one at a time, sized for the e-reader's screen, so nothing
  big is stored on it. Your place is saved as you turn pages, and reaching the last page
  marks the volume finished.
- **Download:** the whole file goes on the e-reader and syncs like a book, by page. Big
  volumes take a while over Wi-Fi and use space.

A comic that's a PDF can only be downloaded.

**Manga direction is set in KOReader.** KOReader doesn't read the reading direction
Armaria has for a series. For right-to-left manga, turn on **Invert page turn taps and
swipes** in KOReader's page turn settings (**Settings → Taps and gestures → Page turns**)
for that book. Long-press it to make it the default for new books. Page numbers are the
same either way, so sync isn't affected.

## How sync behaves

| Format | KOReader → Armaria | Armaria → KOReader |
|---|---|---|
| EPUB | Exact | Exact |
| PDF | Exact page | Exact page |
| CBZ or EPUB comic (downloaded) | Exact page | Exact page |
| MOBI | Close (by percentage) | Not sent: KOReader stays where it is |

- **Only the libraries you can see.** The catalog lists the libraries your account can see
  (see [Users](users.md#library-access)), and a place sent for a book in a library you no
  longer see is ignored.
- **Your place is in one file.** Sync matches the exact file, so formats don't share a
  place: if you read a book's EPUB in the web app and download its PDF to the e-reader,
  the e-reader starts from its own place, and what you read there replaces the EPUB's.
  Read the same format on both.
- **Exact means the same word,** in nearly every EPUB. Where a place can't be matched
  (a chapter with broken markup, say), it falls back to the start of the chapter.
- **MOBI is approximate, and needs the web app first.** Armaria places a MOBI from
  KOReader's percentage, which it can only do once the book has been opened in the web
  app. Before that, a place from KOReader is kept as the start of the book. A place read
  in the web app is never sent to KOReader. Two KOReader e-readers do sync a MOBI exactly
  with each other.
- **Your place can land on the last line of the e-reader's page.** KOReader always shows
  the whole page that contains your place. Its pages break in different places from the web
  app's, so the first words of the web app's page can be anywhere on the e-reader's page,
  even the last line. The text above them is what you'd already read.
- **The newest reading wins.** When KOReader asks "Sync to latest location?", that place
  came from another device after your last reading here.
- **Opening and closing a book without reading doesn't count.** KOReader sends your place
  every time a book closes or the e-reader sleeps. Armaria ignores a place it has already
  seen, so an e-reader left open at an old page doesn't take over.
- **Answering No to "Sync to latest location?" keeps the e-reader's page.** KOReader asks
  that when another device has read further. If you say No and stay where you are, that
  page becomes your place on every device.
- **AZW3 files aren't offered to KOReader,** which can't open them. A book shows its other
  formats there, and a book that only has an AZW3 doesn't show at all. Other OPDS apps see
  every format.

### Finishing a book

- **PDFs and comics** are marked finished when you reach the last page.
- **Other books are marked finished when you mark them Finished in KOReader**, with
  [the Armaria plugin](#4-add-the-armaria-plugin-optional). Without it, KOReader's
  "finished" never reaches Armaria (KOReader can't page past the end, and progress sync
  doesn't carry statuses): mark the book finished in Armaria instead, from the book's page
  or its card menu.
- **Reading a finished book doesn't un-finish it**, on the e-reader or in the web app, so
  looking something up in a book you've finished leaves it out of Continue Reading. To
  read it again, mark it **Reading** in KOReader (with the plugin): it's back in progress
  at your place.
- **On hold changes nothing in Armaria,** and statuses set in Armaria don't reach
  KOReader.

## Known limitations

- **Late offline syncs.** If KOReader can't reach the server, it keeps your place and sends
  it when the network is back, up to four weeks later. KOReader doesn't say when that
  reading happened, so Armaria counts it as new. It only matters if you read offline on the
  e-reader and then on another device before the e-reader reconnects: the e-reader's older
  place then wins. Open the book where you really were and turn a page to put it right.
- **KOReader's scroll mode** sends the page at the top of the screen, so scrolling to the
  end of a PDF may never send its last page, and the PDF isn't marked finished. Mark it
  finished in Armaria.

## If something doesn't work

- **The catalog shows an error or asks to sign in again:** check the address (ending
  `/opds`), your username and the e-reader's password. After 10 wrong passwords within a
  minute, Armaria refuses e-reader sign-ins from that network address for 15 minutes.
  That covers every e-reader at the address, so one with an old password can lock out the
  others.
- **Sync login fails:** the address must end `/kosync`, and you need Login, not Register.
- **Your Armaria username was changed** (an admin can do that in **Settings → Users**):
  e-readers sign in with it, so change it on each e-reader too.
- **You removed the e-reader in Settings → Devices:** its password stops working. Add it
  again for a new one.
- **Behind Cloudflare, nothing loads on the e-reader but the web app works:** Cloudflare's
  bot protection may be blocking KOReader. Check from a computer:

  ```
  curl -A "KOReader/2026.07.1" https://your-server/kosync/healthcheck
  ```

  It should print `{"state":"OK"}`. A web page instead means Cloudflare is blocking it;
  turn bot protection off for this hostname.
- **A book doesn't sync:** it must be a book from Armaria, downloaded from the catalog
  (or the same file). Books you put on the e-reader from elsewhere aren't synced.

### Wi-Fi on a Kobo fails the first time

Turning Wi-Fi on in KOReader shows "Connection failed" and an empty network list, and a
second try connects. Automatic sync can't turn Wi-Fi on by itself, and **Restore Wi-Fi
connection on resume** does nothing.

This happens when the Wi-Fi network is saved in KOReader but not in the Kobo's own
software. It's a [KOReader issue](https://github.com/koreader/koreader/issues/12848), not
something in Armaria, but automatic sync doesn't work until it's fixed. There are two
ways:

- **Connect to the network once in the Kobo's own Wi-Fi settings,** outside KOReader.
- **Or add Armaria's patch for KOReader,** if you'd rather keep the Kobo's own software
  off your network:

  1. Download
     [2-kobo-wifi-fix.lua](https://raw.githubusercontent.com/rthomasv3/Armaria/main/src/Armaria.KOReader/patches/2-kobo-wifi-fix.lua)
     (right-click the link and save it). Keep the file's name: the `2-` at the start tells
     KOReader when to load it.
  2. Connect the Kobo to a computer and copy the file into `.adds/koreader/patches/` on
     the Kobo's drive. Create the `patches` folder if it isn't there.
  3. Eject the Kobo and restart KOReader.
  4. Check it's there: in the file browser, **Tools** (🔧) → **More tools** → **Patch
     management**.

  With the patch, KOReader keeps scanning for a few seconds when the first scan finds
  nothing, and reconnects after sleep using the networks saved in KOReader. Nothing is
  saved in the Kobo's own Wi-Fi settings. It was tested on a Kobo Libra H2O with KOReader
  2026.07.2. To remove it, delete the file and restart KOReader.
