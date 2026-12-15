# Backups and upgrades

## What to back up

Everything Armaria keeps is in its `/data` folder:

| In `/data` | What it is |
|---|---|
| `armaria.db`, `armaria.db-wal`, `armaria.db-shm` | The database: users, libraries, every book's details and your edits, reading progress, bookmarks, reading settings and e-reader passwords. |
| `covers/` | Cover images, including ones you chose or uploaded. The database points at them, so back them up together. |
| `logs/` | Daily log files. Not needed to restore. |

Your book and comic files aren't in `/data`. Armaria never changes them, and only adds
ones uploaded from the app, so back them up however you already do.

## Making a backup

The database is SQLite, and its latest changes can be in `armaria.db-wal` rather than
`armaria.db`. Copying the files while the server runs can catch them halfway through a
write, so **stop Armaria, copy the whole `/data` folder, then start it again:**

```sh
docker compose stop armaria
# copy /data (below)
docker compose start armaria
```

With `/data` in a folder on the host, copy that folder. With a named volume, find its full
name with `docker volume ls` (Compose puts the project name in front, such as
`armaria_armaria-data`) and copy it out with a throwaway container:

```sh
docker run --rm -v armaria_armaria-data:/data:ro -v "$PWD":/backup alpine \
  tar czf /backup/armaria-data.tar.gz -C /data .
```

While it's stopped, anyone reading keeps their place: the app sends their progress once
the server is back.

## Restoring

Stop Armaria, replace everything in `/data` with the backup, and start it again. Restore
into the same version of Armaria the backup came from, or a newer one (see below). For a
named volume:

```sh
docker compose stop armaria
docker run --rm -v armaria_armaria-data:/data -v "$PWD":/backup alpine \
  sh -c 'rm -rf /data/* && tar xzf /backup/armaria-data.tar.gz -C /data'
docker compose start armaria
```

**Moving to another server** is the same: restore `/data` there and mount your libraries.
If a library's folder is at a different path in the new container, change it in
**Settings → Libraries → Edit**: books whose files keep the same paths inside it keep their
progress.

## Upgrading

**Settings → About** tells admins when a newer release is out; the server checks once a
day.

1. Read the release notes on the
   [releases page](https://github.com/rthomasv3/Armaria/releases) (also in
   [CHANGELOG.md](../CHANGELOG.md)).
2. Make a backup.
3. Pull the new image and restart:

   ```sh
   docker compose pull
   docker compose up -d
   ```

The database is updated automatically when the new version starts. The log says when that
happened: "Database upgraded from schema version 1 to 4."

**Which tag you use decides what `pull` gets:**

| Tag | Gets |
|---|---|
| `1.2.3` | Exactly that release, never anything else. |
| `1.2` | The newest 1.2.x: fixes only, and never a change to the database. |
| `1` | The newest 1.x: new features, which may change the database, but nothing that needs you to change your setup. |
| `latest` | The newest release, including a future 2.0, which might. |

Pre-releases (`1.3.0-rc.1`) only ever get their own tag, so none of these move to one.

**An older version won't start on a database a newer version has changed.** It stops, with
"This database was last used by a newer version of Armaria" in the log, and leaves the
database as it is. To undo an upgrade, go back to the image you had and restore the backup
you made before upgrading.

**A release that only changes the last number never changes the database.** Going from
1.2.3 to 1.2.4 leaves it as it was, so to undo that upgrade you only go back to the image
you had: there's nothing to restore. A release that changes the middle number (1.2 to 1.3)
may change the database, and going back from one of those needs the backup.

**The app on phones and computers updates itself.** After the server is upgraded, an
installed app downloads the new version the next time it's opened, and switches to it once
the app has been closed and opened again. Until then **Settings → About** says the device
has a different version, with **Update now** to switch straight away.
