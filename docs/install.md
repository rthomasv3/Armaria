# Install

Armaria runs as a container. You need Docker or Podman. The image runs on 64-bit Intel/AMD
(amd64) and ARM (arm64), such as a home server, a NAS that runs containers, or a Raspberry
Pi 4 or 5. The same image name works on both: Docker picks the right one.

The image is published in two places, with the same tags:

- Docker Hub: `rthomasv3/armaria`
- GitHub: `ghcr.io/rthomasv3/armaria`

## 1. Start it

Armaria is one container, so one command starts it. Put the folder your books and comics
are in where it says `/path/to/library`:

```sh
docker run -d --name armaria -p 8080:8080 -e TZ=Etc/UTC \
  -v armaria-data:/data -v /path/to/library:/library \
  --restart unless-stopped rthomasv3/armaria:1
```

A compose file says the same thing in a file you can keep and change, and it's what the
rest of these pages use. It needs a compose tool: Docker Desktop and Docker's own Linux
packages come with one (`docker compose version` tells you), and for Podman see
[Fedora, RHEL and Podman](#fedora-rhel-and-podman).

Save this as `compose.yaml` (it's the [`compose.yaml`](../compose.yaml) in this
repository):

```yaml
services:
  armaria:
    image: rthomasv3/armaria:1
    ports:
      - "8080:8080"
    environment:
      TZ: Etc/UTC
    volumes:
      - armaria-data:/data
      - ./library:/library
    restart: unless-stopped

volumes:
  armaria-data:
```

Change `./library` to the folder your books are in (or put them in a `library` folder next
to `compose.yaml`), set `TZ` to your time zone (such as `America/Chicago`) so the logs
show your local time, add any other [settings](#settings) you want, and run
`docker compose up -d`.
In Portainer, paste it as a new stack instead.

Armaria is now at `http://<your server>:8080`, and you can set it up and read in a browser
straight away. Installing the app on a phone and reading offline need HTTPS, and so does
using Armaria safely away from home: see [HTTPS](https.md). Adding HTTPS later changes
nothing about your account or your libraries.

**Which tag:** `1` follows every 1.x release, `1.2` only fixes within 1.2, and `latest` is
always the newest release, including a future 2.0 that may need you to change something
first. Pre-releases (like `1.3.0-rc.1`) only ever get their own tag. See
[Backups and upgrades](backups-and-upgrades.md).

## 2. The two folders

| In the container | What it is |
|---|---|
| `/data` | Armaria's own data: the database, covers and logs. Back this up. |
| `/library` | Your books and comics. Armaria never changes, moves or deletes them. It only adds files uploaded from the app. |

**`/data` must be on a local disk, never a network share (SMB, NFS).** The database is
SQLite, whose file locking doesn't work reliably over a network share, and its write-ahead
log doesn't work there at all. A named volume, as above, is the simplest choice. If you use
a folder on the host instead, it must be writable by the container's user (uid 1654):

```sh
sudo chown -R 1654:1654 /srv/armaria-data
```

With rootless Podman, run it as `podman unshare chown -R 1654:1654 /srv/armaria-data`
instead.

**`/library` can be anywhere, including a NAS share.** Armaria never changes, moves or
deletes your files, and only adds one when it's uploaded from the app. To rule that out too,
mount the library read-only by adding `:ro` (`./library:/library:ro`); uploads are then
refused. The folder needs to be readable by uid 1654, and writable by it to take uploads.
You don't have to use `/library`: mount as many folders as you like, wherever you like, and
point each library at its folder when you add it (step 4). How to name the files inside is
in [Libraries](libraries.md).

To use an SMB share as the library without mounting it on the host first, let Docker mount
it. Put the user name and password in an `.env` file next to `compose.yaml` (`NAS_USER=...`,
`NAS_PASSWORD=...`), never in the file itself, and use the NAS's IP address: the host
mounts the share, and usually can't resolve `.local` names. The host may need the
`cifs-utils` package.

```yaml
volumes:
  armaria-library:
    driver: local
    driver_opts:
      type: cifs
      device: "//192.168.1.10/books"
      o: "addr=192.168.1.10,username=${NAS_USER},password=${NAS_PASSWORD},uid=1654,gid=1654,file_mode=0664,dir_mode=0775,vers=3.0"
```

Then mount it in the service with `- armaria-library:/library`, in place of `./library`.

### Fedora, RHEL and Podman

Two changes are needed on these, in `compose.yaml` or in the `docker run` command:

- **With SELinux (Fedora, RHEL and their relatives), add `z` to a folder you mount from
  the host:** `./library:/library:z`. Without it the container isn't allowed to read the
  folder at all. `z` gives the folder a label that lets containers in, so use it on your
  library folder, not on a whole home or system folder. Named volumes, like
  `armaria-data`, don't need it.
- **With Podman, give the image's full name:** `docker.io/rthomasv3/armaria:1`. Podman
  doesn't assume Docker Hub the way Docker does, so the short name makes it ask which
  registry you mean, or fail when it can't ask.

With Podman the commands are `podman` and `podman compose`, in place of `docker` and
`docker compose`. `podman compose` needs a compose tool installed as well:
`podman-compose` or `docker-compose`.

## 3. Create the admin account

Open Armaria in a browser. The first page asks for a **setup code**, a username and a
password: that becomes the admin account. You can add other people later in
**Settings → Users** (see [Users](users.md)).

The setup code is in the server's log until the admin account exists:

```sh
docker compose logs armaria | grep "setup code"
```

(`docker logs armaria | grep "setup code"`, if you started it with `docker run`.)

```
[2026-12-09 07:33:46.541 +00:00] [setup] Open Armaria in a browser and enter setup code 3WT2-RXTM-BNN8
```

The `[setup]` line is logged whatever `ARMARIA_LOG_LEVEL` is. A new code is made each time
the server starts, until setup is done. If you'd rather choose
it, set `ARMARIA_SETUP_CODE` (see below); it's ignored once the admin exists.

## 4. Add your libraries

In **Settings → Libraries**, choose **Add library**. A library has a name, a folder and a
type:

- **Books**: EPUB, AZW3, MOBI and PDF, organized by title.
- **Comics**: CBZ, EPUB comics and PDF, organized by series. Manga goes here too.

Pick the folder (for example `/library/Books`), and Armaria scans it straight away. The
first scan reads every file before any book shows up, which takes a while for a big
library or a network share. Then the books appear, and covers fill in over the next
minutes. Libraries can't overlap, and a library's type can't be changed after it's added.

After that, new files are found on their own: within a minute or so for a folder on the
server's own disk (a file watcher), and within a few minutes on a network share. A network
share can't report changes (nor can a FUSE mount, such as mergerfs or an Unraid user
share), so there Armaria lists the library's top folder every minute: a new
author or series folder shows up there, and so does a new book in an existing author
folder or a new volume in an existing series folder, since that changes the folder's
date. A file added deeper than that waits for the next scheduled scan. Every library is scanned when the server starts and then every hour,
and **Scan** in **Settings → Libraries** scans one straight away.

Files Armaria can't import (DRM, a password-protected PDF, a format it doesn't read, a
damaged file, a comic nested too deep in folders) are listed in **Settings → Logs** with
the reason: search there for "Can't import". The full list is in
[Libraries](libraries.md#files-that-arent-imported).

## Settings

Armaria is configured with environment variables, all optional. Add them to the service
in `compose.yaml`:

```yaml
services:
  armaria:
    # ...
    environment:
      TZ: America/Chicago
      ARMARIA_CONTACT_EMAIL: you@example.com
```

| Variable | Default | What it does |
|---|---|---|
| `TZ` | `UTC` | Time zone for the log, as a tz database name (`America/Chicago`, `Europe/Berlin`): the times in it, and when each day's log file starts. Reading progress doesn't depend on it. |
| `ARMARIA_SETUP_CODE` | generated | The first-run setup code. Ignored once the admin account exists, so it's harmless to leave set. |
| `ARMARIA_CONTACT_EMAIL` | none | Your email address, sent to Open Library with metadata lookups. Open Library then allows 3 requests a second instead of 1, and can reach you if something goes wrong. |
| `ARMARIA_SCAN_INTERVAL` | `60` | Minutes between scheduled scans of every library. `0` turns them off (new files are still found as described above). |
| `ARMARIA_LOG_LEVEL` | `info` | How much goes in the log: `debug`, `info`, `warn` or `error`. `warn` and `error` leave out routine lines, such as who signed in. |
| `ARMARIA_LOG_RETENTION_DAYS` | `30` | Days of daily log files to keep. |
| `ARMARIA_UPDATE_CHECK` | `on` | Once a day, the server asks GitHub whether a newer release of Armaria is out, and tells admins in **Settings → About**. `off` stops it. |

A value that isn't valid is ignored, with a warning in the log, and the default is used.

**The log** is in **Settings → Logs**, for admins, and in `docker compose logs armaria`.
Besides the server's own lines, it has errors from the web app on anyone's device, as
warnings that start "Web app error from", with the user, the device, the page and what went
wrong: the place to look when something misbehaves on a phone or tablet.
`ARMARIA_LOG_LEVEL: error` leaves them out.

`ARMARIA_DATA_DIR` moves the data folder. In the container it's `/data` unless you set
this, and there's no reason to: mount your volume at `/data`.

**What Armaria contacts.** The server reaches the internet for two things:

- [Open Library](https://openlibrary.org), to look up books by ISBN after a scan, and when
  you use Identify or choose an Open Library cover. It sends the ISBN or your search, and
  your email address only if you set `ARMARIA_CONTACT_EMAIL`. There's no setting to turn
  the lookups off.
- GitHub, to ask whether a newer release of Armaria is out: once when the server starts,
  then once a day. The request carries nothing about your server, your library or the
  people using it, not even the version you run. `ARMARIA_UPDATE_CHECK: "off"` turns it
  off.

## A fuller example

A setup with the books and comics on a NAS, reached from anywhere through a
[Cloudflare Tunnel](https.md#cloudflare-tunnel). No port is published: only `cloudflared`
talks to Armaria, over the Docker network.

```yaml
services:
  armaria:
    image: rthomasv3/armaria:1
    environment:
      TZ: America/Chicago
      ARMARIA_CONTACT_EMAIL: ${CONTACT_EMAIL}
    volumes:
      - armaria-data:/data
      - nas-books:/library/Books
      - nas-comics:/library/Comics
    restart: unless-stopped

  cloudflared:
    image: cloudflare/cloudflared:latest
    command: tunnel --no-autoupdate run
    environment:
      TUNNEL_TOKEN: ${TUNNEL_TOKEN}
    restart: unless-stopped

volumes:
  armaria-data:
  nas-books:
    driver: local
    driver_opts:
      type: cifs
      device: "//192.168.1.10/books"
      o: "addr=192.168.1.10,username=${NAS_USER},password=${NAS_PASSWORD},uid=1654,gid=1654,vers=3.0"
  nas-comics:
    driver: local
    driver_opts:
      type: cifs
      device: "//192.168.1.10/comics"
      o: "addr=192.168.1.10,username=${NAS_USER},password=${NAS_PASSWORD},uid=1654,gid=1654,vers=3.0"
```

The secrets go in an `.env` file next to it (or the stack's environment variables in
Portainer):

```sh
CONTACT_EMAIL=you@example.com
NAS_USER=armaria
NAS_PASSWORD=...
TUNNEL_TOKEN=...
```

In Armaria, add a Books library at `/library/Books` and a Comics library at
`/library/Comics`.

## Next

- [HTTPS](https.md): needed for the phone app, offline reading and use away from home.
- [Phones and offline reading](phones-and-offline.md): installing the app and downloading
  books.
- [Libraries](libraries.md): how to name and organize books and comics.
- [Users](users.md): adding people, and what each one can see and do.
- [E-readers](e-readers.md): the catalog and progress sync in KOReader.
- [Backups and upgrades](backups-and-upgrades.md).
