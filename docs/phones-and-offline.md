# Phones and offline reading

Armaria's app is its website, so there's nothing to get from an app store. On a phone,
tablet or computer you can install it, so it opens like any other app, and download books
to read with no connection.

Both need Armaria to be reached over HTTPS: see [HTTPS](https.md). (On the server's own
machine, `http://localhost` works too.)

## Install the app

Open Armaria in your browser and use the browser's own install option:

- **iPhone and iPad:** in Safari, **Share → Add to Home Screen**. Apple's steps are in
  [Turn a website into an app in Safari on iPhone](https://support.apple.com/guide/iphone/open-as-web-app-iphea86e5236/ios).
- **Android and computers:** in Chrome or Edge, the browser's **Install** option. Chrome's
  steps are in [Use web apps](https://support.google.com/chrome/answer/9658361).

An app installed on an iPhone or iPad before Armaria 1.1.0 has no launch screen until it's
removed from the home screen and added again.

Where those options are changes from one version to the next, which is why this links to
the makers' own pages.

You can read and download without installing, but installing protects your downloads: a
browser can clear what a website has stored on the device, and doesn't do that to an
installed app. Until then, the **Downloads** page says "Install Armaria to keep your
downloads".

## Download books

- **One book:** **Download** on the book's page, or in a book's ⋮ menu.
- **A series:** **Download unread** on the series page takes every book in it you haven't
  finished, and tells you the size first.

A download is the file **Read** would open: the edition and format you read last, or the
first choice when you haven't opened the book yet.

Downloads go one at a time, while the app is open. Without a connection they pause, and
they carry on from where they stopped when the connection is back or the app is opened
again.

The **Downloads** page lists what's on the device and what's still arriving, with the
space used ("4 books · 1.2 GB of ~40 GB"). **Remove download** in a book's ⋮ menu takes it
off the device again. When the device is full, a download stops with "Not enough space on
this device".

**Which browsers can download:** a current Chrome, Edge or Firefox, or Safari 26 or later.
On an iPhone or iPad that means iOS or iPadOS 26 or later. In an older browser the
Downloads page says downloads aren't available; everything else works.

## Reading offline

Open the app with no connection and it starts on **Downloads**. Open a book from there.

What works offline, in a downloaded book:

- Reading, in every format, with your reading settings.
- Bookmarks, and search inside the book.
- **Mark as finished**, **Mark as unread** and **Start over**.

What needs the server:

- The rest of your library: browsing, searching it, and books you haven't downloaded.
- The dictionary.
- Signing out.

Your place, statuses and bookmarks are kept on the device and sent when the server can be
reached again. If you've read further on another device in the meantime, the newer reading
wins.

## Downloads and your account

- **Downloads follow the library.** When a book's file changes on the server, the device
  gets the new one the next time it's connected. When a book is removed from the library,
  its download is removed too. So are downloads from a library an admin stops sharing with
  you. A device that's offline keeps them until it next connects.
- **Downloads belong to the person signed in on that device.** Signing out removes them,
  after asking: "Sign out and remove your 4 downloaded books (1.2 GB) from this device?"
