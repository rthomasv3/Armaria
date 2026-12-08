using Microsoft.Data.Sqlite;

namespace Armaria.Server.DataAccess.Migrations;

// The core schema. Until the first real deployment this migration is edited in place as
// tables are added; after that, changes go in new migrations.
//
// Conventions: INTEGER PRIMARY KEY ids, <table>_id foreign keys (user_id for app_user),
// timestamps as INTEGER Unix milliseconds UTC in *_at columns, enum-like values as
// lowercase TEXT with a CHECK constraint.
public sealed class Db001_CoreSchema : IMigration
{
    public int Version => 1;

    public void Up(SqliteConnection connection)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = UsersAndAuth + Libraries + Files + Organisation + Reading + Indexes;
        command.ExecuteNonQuery();
    }

    private const string UsersAndAuth = @"
        -- Not 'user': reserved in PostgreSQL and standard SQL.
        CREATE TABLE app_user (
            id            INTEGER PRIMARY KEY,
            username      TEXT    NOT NULL UNIQUE COLLATE NOCASE,
            password_hash TEXT    NOT NULL,  -- self-describing PHC string
            role          TEXT    NOT NULL CHECK (role IN ('admin', 'user')),
            created_at    INTEGER NOT NULL
        );

        -- App installs and e-readers. Revoking a device deletes its row.
        CREATE TABLE device (
            id            INTEGER PRIMARY KEY,
            user_id       INTEGER NOT NULL REFERENCES app_user (id) ON DELETE CASCADE,
            name          TEXT    NOT NULL,
            type          TEXT    NOT NULL CHECK (type IN ('app', 'ereader')),
            install_id    TEXT,              -- app devices: ID generated on first run
            password_hash TEXT,              -- e-readers: slow hash of MD5(device password)
            created_at    INTEGER NOT NULL,
            last_used_at  INTEGER,
            UNIQUE (user_id, install_id)
        );

        CREATE TABLE session (
            id           INTEGER PRIMARY KEY,
            user_id      INTEGER NOT NULL REFERENCES app_user (id) ON DELETE CASCADE,
            device_id    INTEGER NOT NULL REFERENCES device (id) ON DELETE CASCADE,
            token_hash   TEXT    NOT NULL UNIQUE,  -- SHA-256 of the token, never the token
            created_at   INTEGER NOT NULL,
            last_used_at INTEGER NOT NULL,
            expires_at   INTEGER NOT NULL
        );
    ";

    private const string Libraries = @"
        CREATE TABLE library (
            id         INTEGER PRIMARY KEY,
            name       TEXT    NOT NULL,
            root_path  TEXT    NOT NULL,     -- inside the container, e.g. /library/Books
            type       TEXT    NOT NULL CHECK (type IN ('books', 'comics')),
            created_at INTEGER NOT NULL
        );

        CREATE TABLE series (
            id         INTEGER PRIMARY KEY,
            library_id INTEGER NOT NULL REFERENCES library (id) ON DELETE CASCADE,
            name       TEXT    NOT NULL,
            sort_name  TEXT    NOT NULL,
            created_at INTEGER NOT NULL,
            UNIQUE (library_id, name COLLATE NOCASE)
        );

        -- Comics: Berserk -> Standard / Deluxe.
        CREATE TABLE series_edition (
            id         INTEGER PRIMARY KEY,
            series_id  INTEGER NOT NULL REFERENCES series (id) ON DELETE CASCADE,
            name       TEXT    NOT NULL DEFAULT 'Standard',
            -- Set by hand on the series page; NULL = not set. 'vertical' = a webtoon series.
            reading_direction TEXT CHECK (reading_direction IN ('ltr', 'rtl', 'vertical')),
            created_at INTEGER NOT NULL,
            UNIQUE (series_id, name COLLATE NOCASE)
        );

        -- Cover images live on disk under /data/covers/<public_id>; a changed cover gets a new row.
        -- Until processed_at is set, only the original exists (covers/pending/<public_id>) and
        -- the cover worker still has to make the three sizes.
        CREATE TABLE cover (
            id           INTEGER PRIMARY KEY,
            public_id    TEXT    NOT NULL UNIQUE,  -- random 128-bit; the only id in cover URLs
            source       TEXT    NOT NULL CHECK (source IN ('embedded', 'online', 'upload')),
            width        INTEGER NOT NULL,         -- the full size's (read from the original's header)
            height       INTEGER NOT NULL,
            processed_at INTEGER,                  -- NULL = sizes not made yet
            created_at   INTEGER NOT NULL
        );

        CREATE TABLE book (
            id                INTEGER PRIMARY KEY,
            library_id        INTEGER NOT NULL REFERENCES library (id) ON DELETE CASCADE,
            title             TEXT    NOT NULL,
            sort_title        TEXT    NOT NULL,
            subtitle          TEXT,
            description       TEXT,
            -- Comics only (NULL in Books libraries); both numbers NULL = Specials group.
            series_edition_id INTEGER REFERENCES series_edition (id) ON DELETE SET NULL,
            volume_number     REAL,             -- issues (#001) are kept here too
            volume_kind       TEXT CHECK (volume_kind IN ('volume', 'issue')),  -- NULL when no volume number
            chapter_number    REAL,
            -- From ComicInfo Manga at import, editable; NULL = not set (the series edition's,
            -- else the device's, applies).
            reading_direction TEXT CHECK (reading_direction IN ('ltr', 'rtl', 'vertical')),
            created_at        INTEGER NOT NULL,
            updated_at        INTEGER NOT NULL
        );

        -- Visibility: private_to_user_id NULL = shared (incl. scanned, unowned files).
        CREATE TABLE edition (
            id                 INTEGER PRIMARY KEY,
            book_id            INTEGER NOT NULL REFERENCES book (id) ON DELETE CASCADE,
            name               TEXT    NOT NULL DEFAULT 'Standard',
            private_to_user_id INTEGER REFERENCES app_user (id) ON DELETE CASCADE,
            publisher          TEXT,
            published_year     INTEGER,
            isbn               TEXT,
            language           TEXT,
            page_count         INTEGER,
            cover_id           INTEGER REFERENCES cover (id) ON DELETE SET NULL,
            -- Automatic online lookup by ISBN. pending = waiting for the lookup worker;
            -- failed = retried after the next scan; matched / not_found / no_isbn are final
            -- (Identify and Refresh still work).
            lookup_state       TEXT    NOT NULL DEFAULT 'pending'
                               CHECK (lookup_state IN ('pending', 'matched', 'not_found', 'failed', 'no_isbn')),
            lookup_at          INTEGER,          -- the last attempt; NULL = never tried
            openlibrary_key    TEXT,             -- the matched record, e.g. /books/OL3418158M; Refresh re-fetches it
            created_at         INTEGER NOT NULL,
            updated_at         INTEGER NOT NULL
        );
    ";

    private const string Files = @"
        -- The bytes on disk. sha256 is indexed, not unique: the scanner can find the same
        -- bytes at two paths; uploads never store a second copy.
        CREATE TABLE stored_file (
            id            INTEGER PRIMARY KEY,
            library_id    INTEGER NOT NULL REFERENCES library (id) ON DELETE CASCADE,
            relative_path TEXT    NOT NULL,  -- relative to the library root
            sha256        TEXT    NOT NULL,
            koreader_md5  TEXT    NOT NULL,  -- KOReader's partial MD5, for sync matching
            size_bytes    INTEGER NOT NULL,
            modified_at   INTEGER NOT NULL,  -- file mtime: skip rehashing unchanged files
            missing_since INTEGER,           -- NULL = present
            text_length   INTEGER,           -- books: characters of text, estimated by the web reader; NULL until opened there
            created_at    INTEGER NOT NULL,
            UNIQUE (library_id, relative_path)
        );

        -- Per-file resource index: EPUB spine items, MOBI sections, PDF/CBZ pages.
        CREATE TABLE stored_file_resource (
            stored_file_id INTEGER NOT NULL REFERENCES stored_file (id) ON DELETE CASCADE,
            resource_index INTEGER NOT NULL,
            size_bytes     INTEGER NOT NULL,
            entry_name     TEXT,             -- CBZ: image entry in the zip
            width          INTEGER,          -- CBZ: page pixel size
            height         INTEGER,
            double_page    INTEGER NOT NULL DEFAULT 0,  -- CBZ: ComicInfo's DoublePage flag
            PRIMARY KEY (stored_file_id, resource_index)
        ) WITHOUT ROWID;

        -- One format of one edition. stored_file is reference counted: no cascade, so a
        -- stored file can't be deleted while any file row still points at it.
        CREATE TABLE file (
            id                   INTEGER PRIMARY KEY,
            edition_id           INTEGER NOT NULL REFERENCES edition (id) ON DELETE CASCADE,
            stored_file_id       INTEGER NOT NULL REFERENCES stored_file (id),
            format               TEXT    NOT NULL CHECK (format IN ('epub', 'azw3', 'mobi', 'cbz', 'pdf')),
            derived_from_file_id INTEGER REFERENCES file (id) ON DELETE SET NULL,
            created_at           INTEGER NOT NULL,
            UNIQUE (edition_id, stored_file_id)
        );
    ";

    private const string Organisation = @"
        -- Matched by name: two real authors with the same name would merge.
        CREATE TABLE person (
            id         INTEGER PRIMARY KEY,
            name       TEXT    NOT NULL UNIQUE COLLATE NOCASE,
            sort_name  TEXT    NOT NULL,
            created_at INTEGER NOT NULL
        );

        -- role: MARC relator code (aut, ill, pnc, ...). No CHECK: an open list.
        CREATE TABLE book_contributor (
            book_id   INTEGER NOT NULL REFERENCES book (id) ON DELETE CASCADE,
            person_id INTEGER NOT NULL REFERENCES person (id) ON DELETE CASCADE,
            role      TEXT    NOT NULL,
            ordinal   INTEGER NOT NULL,
            PRIMARY KEY (book_id, person_id, role)
        ) WITHOUT ROWID;

        -- Books libraries, plus ComicInfo AlternateSeries. position NULL = no position.
        CREATE TABLE book_series (
            book_id   INTEGER NOT NULL REFERENCES book (id) ON DELETE CASCADE,
            series_id INTEGER NOT NULL REFERENCES series (id) ON DELETE CASCADE,
            position  REAL,
            PRIMARY KEY (book_id, series_id)
        ) WITHOUT ROWID;

        -- Canonical genres only; aliases are a hard-coded list in code.
        CREATE TABLE genre (
            id   INTEGER PRIMARY KEY,
            name TEXT    NOT NULL UNIQUE COLLATE NOCASE
        );

        CREATE TABLE book_genre (
            book_id  INTEGER NOT NULL REFERENCES book (id) ON DELETE CASCADE,
            genre_id INTEGER NOT NULL REFERENCES genre (id) ON DELETE CASCADE,
            PRIMARY KEY (book_id, genre_id)
        ) WITHOUT ROWID;

        CREATE TABLE tag (
            id   INTEGER PRIMARY KEY,
            name TEXT    NOT NULL UNIQUE COLLATE NOCASE
        );

        CREATE TABLE book_tag (
            book_id INTEGER NOT NULL REFERENCES book (id) ON DELETE CASCADE,
            tag_id  INTEGER NOT NULL REFERENCES tag (id) ON DELETE CASCADE,
            PRIMARY KEY (book_id, tag_id)
        ) WITHOUT ROWID;
    ";

    private const string Reading = @"
        -- One current position per user per edition (the typed position shape).
        CREATE TABLE progress (
            user_id           INTEGER NOT NULL REFERENCES app_user (id) ON DELETE CASCADE,
            edition_id        INTEGER NOT NULL REFERENCES edition (id) ON DELETE CASCADE,
            file_id           INTEGER NOT NULL REFERENCES file (id) ON DELETE CASCADE,
            resource_index    INTEGER NOT NULL,
            progression       REAL    NOT NULL,
            total_progression REAL,          -- server-computed; NULL until the resource index exists
            anchor_kind       TEXT    NOT NULL CHECK (anchor_kind IN ('none', 'cfi', 'koreader_xpointer')),
            anchor            TEXT,
            read_at           INTEGER NOT NULL,  -- when the reading happened (clock-corrected)
            device_id         INTEGER REFERENCES device (id) ON DELETE SET NULL,
            PRIMARY KEY (user_id, edition_id)
        );

        -- No row = never touched (unread). An 'unread' row is Mark as unread: it remembers
        -- when progress was cleared, so updates from before then are rejected.
        CREATE TABLE reading_status (
            user_id    INTEGER NOT NULL REFERENCES app_user (id) ON DELETE CASCADE,
            book_id    INTEGER NOT NULL REFERENCES book (id) ON DELETE CASCADE,
            status     TEXT    NOT NULL CHECK (status IN ('unread', 'in_progress', 'finished')),
            started_at INTEGER,              -- first reading or Start Over; NULL if never started
            changed_at INTEGER NOT NULL,
            PRIMARY KEY (user_id, book_id)
        );

        -- A user's reading speed in characters of text a minute, measured by the web reader.
        -- No row = not measured yet.
        CREATE TABLE reading_speed (
            user_id          INTEGER PRIMARY KEY REFERENCES app_user (id) ON DELETE CASCADE,
            chars_per_minute REAL    NOT NULL CHECK (chars_per_minute > 0),
            minutes          REAL    NOT NULL CHECK (minutes >= 0),  -- reading time measured behind it
            updated_at       INTEGER NOT NULL
        );

        -- What each e-reader last pushed, or was last sent by a pull: the same string pushed
        -- again is a no-op. With the model and id KOReader pushed it with (Kobo_storm, a hex
        -- id), sent back with that place so KOReader recognises it as its own; a pull keeps them.
        CREATE TABLE koreader_last_push (
            device_id          INTEGER NOT NULL REFERENCES device (id) ON DELETE CASCADE,
            edition_id         INTEGER NOT NULL REFERENCES edition (id) ON DELETE CASCADE,
            progress           TEXT    NOT NULL,
            pushed_at          INTEGER NOT NULL,
            koreader_device    TEXT,
            koreader_device_id TEXT,
            PRIMARY KEY (device_id, edition_id)
        );

        -- One app device's reading settings. No row = the defaults;
        -- a NULL theme follows the app's light / dark. The font is checked in code against
        -- the bundled list, so a new font needs no schema change.
        CREATE TABLE reading_settings (
            device_id    INTEGER PRIMARY KEY REFERENCES device (id) ON DELETE CASCADE,
            theme        TEXT    CHECK (theme IN ('light', 'sepia', 'dark', 'black')),
            tint         INTEGER NOT NULL CHECK (tint BETWEEN 0 AND 100),
            font         TEXT    NOT NULL,
            size         INTEGER NOT NULL CHECK (size BETWEEN 70 AND 200),
            spacing      TEXT    NOT NULL CHECK (spacing IN ('tight', 'normal', 'loose')),
            margins      TEXT    NOT NULL CHECK (margins IN ('narrow', 'normal', 'wide')),
            align        TEXT    NOT NULL CHECK (align IN ('left', 'justify', 'book')),
            hyphenate    INTEGER NOT NULL,
            layout       TEXT    NOT NULL CHECK (layout IN ('pages', 'scroll')),
            spreads      INTEGER NOT NULL,
            animated     INTEGER NOT NULL,
            show_time    INTEGER NOT NULL,
            show_percent INTEGER NOT NULL,
            show_bar     INTEGER NOT NULL,
            pdf_layout     TEXT    NOT NULL CHECK (pdf_layout IN ('pages', 'scroll')),  -- PDFs' own layout
            pdf_dark_pages INTEGER NOT NULL,  -- PDFs: pages inverted in the Dark and Black themes
            comic_direction TEXT  NOT NULL CHECK (comic_direction IN ('ltr', 'rtl')),  -- comics that don't set their own
            comic_layout   TEXT    NOT NULL CHECK (comic_layout IN ('pages', 'scroll')),  -- comics' own layout
            comic_shift    INTEGER NOT NULL,  -- comics: page 2 alone too, pairing the rest one later
            updated_at   INTEGER NOT NULL
        );

        -- Spots a user saved by hand. Per file, not per edition: an anchor
        -- only works in its file's bytes. The position columns are progress's.
        CREATE TABLE bookmark (
            id                INTEGER PRIMARY KEY,
            user_id           INTEGER NOT NULL REFERENCES app_user (id) ON DELETE CASCADE,
            file_id           INTEGER NOT NULL REFERENCES file (id) ON DELETE CASCADE,
            resource_index    INTEGER NOT NULL,
            progression       REAL    NOT NULL,
            total_progression REAL,          -- server-computed, as on progress
            anchor_kind       TEXT    NOT NULL CHECK (anchor_kind IN ('none', 'cfi')),
            anchor            TEXT,
            snippet           TEXT,          -- ~100 characters of text from the spot; NULL with none
            created_at        INTEGER NOT NULL
        );
    ";

    // Foreign keys that queries filter or join on, and that cascades need to find
    // child rows quickly (SQLite doesn't index foreign keys automatically).
    private const string Indexes = @"
        CREATE INDEX idx_device_user ON device (user_id);
        CREATE INDEX idx_session_user ON session (user_id);
        CREATE INDEX idx_session_device ON session (device_id);
        CREATE INDEX idx_book_library ON book (library_id);
        -- Browsing: walking these in order is how a page of the title / date-added sort is
        -- found without sorting every book.
        CREATE INDEX idx_book_sort_title ON book (sort_title COLLATE NOCASE, id);
        CREATE INDEX idx_book_created ON book (created_at, id);
        CREATE INDEX idx_book_series_edition ON book (series_edition_id);
        CREATE INDEX idx_edition_book ON edition (book_id);
        CREATE INDEX idx_edition_private_to ON edition (private_to_user_id);
        CREATE INDEX idx_edition_cover ON edition (cover_id);
        CREATE INDEX idx_edition_lookup_pending ON edition (id) WHERE lookup_state = 'pending';
        CREATE INDEX idx_edition_lookup_failed ON edition (id) WHERE lookup_state = 'failed';
        CREATE INDEX idx_cover_unprocessed ON cover (id) WHERE processed_at IS NULL;
        CREATE INDEX idx_stored_file_sha256 ON stored_file (sha256);
        CREATE INDEX idx_stored_file_koreader_md5 ON stored_file (koreader_md5);
        CREATE INDEX idx_file_edition ON file (edition_id);
        CREATE INDEX idx_file_stored_file ON file (stored_file_id);
        CREATE INDEX idx_file_derived_from ON file (derived_from_file_id);
        CREATE INDEX idx_book_contributor_person ON book_contributor (person_id);
        CREATE INDEX idx_book_series_series ON book_series (series_id);
        CREATE INDEX idx_book_genre_genre ON book_genre (genre_id);
        CREATE INDEX idx_book_tag_tag ON book_tag (tag_id);
        CREATE INDEX idx_progress_edition ON progress (edition_id);
        CREATE INDEX idx_progress_file ON progress (file_id);
        CREATE INDEX idx_progress_device ON progress (device_id);
        CREATE INDEX idx_reading_status_book ON reading_status (book_id);
        CREATE INDEX idx_koreader_last_push_edition ON koreader_last_push (edition_id);
        CREATE INDEX idx_bookmark_file_user ON bookmark (file_id, user_id);
        -- One bookmark per exact spot: adding it again (a retry whose answer was lost, or
        -- another device on the same layout) finds the one stored. A page has no anchor, and
        -- SQLite counts NULLs as different, hence the COALESCE. Also serves the user cascade.
        CREATE UNIQUE INDEX idx_bookmark_spot ON bookmark (user_id, file_id, resource_index, progression, COALESCE(anchor, ''));
    ";
}
