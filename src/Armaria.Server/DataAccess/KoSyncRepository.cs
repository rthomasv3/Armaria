using System;
using Microsoft.Data.Sqlite;
using Armaria.Server.DataAccess.Abstractions;
using Armaria.Server.DataAccess.Data;

namespace Armaria.Server.DataAccess;

public sealed class KoSyncRepository : IKoSyncRepository
{
    private readonly ConnectionManager _connectionManager;

    public KoSyncRepository(ConnectionManager connectionManager)
    {
        _connectionManager = connectionManager;
    }

    public KoSyncFileData FindFile(string koreaderMd5, long userId)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteCommand select = connection.CreateCommand();
        select.CommandText = $@"
            SELECT e.book_id, e.id, f.id, f.format,
                   (SELECT COUNT(*) FROM stored_file_resource r WHERE r.stored_file_id = s.id),
                   {LibraryRepository.TypeOfFile}
            FROM stored_file s
            JOIN file f ON f.stored_file_id = s.id
            JOIN edition e ON e.id = f.edition_id
            LEFT JOIN progress p ON p.user_id = @userId AND p.edition_id = e.id
            WHERE s.koreader_md5 = @md5 AND s.missing_since IS NULL AND {BookVisibility.VisibleLibraryOfEdition}
            ORDER BY COALESCE(p.read_at, -1) DESC, e.id, f.id
            LIMIT 1";
        select.Parameters.AddWithValue("@md5", koreaderMd5);
        select.Parameters.AddWithValue("@userId", userId);
        using SqliteDataReader reader = select.ExecuteReader();
        KoSyncFileData file = null;
        if (reader.Read())
        {
            file = new KoSyncFileData
            {
                BookId = reader.GetInt64(0),
                EditionId = reader.GetInt64(1),
                FileId = reader.GetInt64(2),
                Format = MetadataRepository.ParseFormat(reader.GetString(3)),
                ResourceCount = reader.GetInt32(4),
                LibraryType = LibraryRepository.FromDbValue(reader.GetString(5)),
            };
        }
        return file;
    }

    public KoSyncLastPushData GetLastPush(long deviceId, long editionId)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteCommand select = connection.CreateCommand();
        select.CommandText = @"SELECT progress, koreader_device, koreader_device_id FROM koreader_last_push
            WHERE device_id = @deviceId AND edition_id = @editionId";
        select.Parameters.AddWithValue("@deviceId", deviceId);
        select.Parameters.AddWithValue("@editionId", editionId);
        using SqliteDataReader reader = select.ExecuteReader();
        return reader.Read()
            ? new KoSyncLastPushData
            {
                Progress = reader.GetString(0),
                KoReaderDevice = reader.IsDBNull(1) ? null : reader.GetString(1),
                KoReaderDeviceId = reader.IsDBNull(2) ? null : reader.GetString(2),
            }
            : null;
    }

    public void SetPushed(long deviceId, long editionId, string progress, long at, string koreaderDevice, string koreaderDeviceId)
    {
        Upsert(deviceId, editionId, progress, at, koreaderDevice, koreaderDeviceId, @"
            INSERT INTO koreader_last_push (device_id, edition_id, progress, pushed_at, koreader_device, koreader_device_id)
            VALUES (@deviceId, @editionId, @progress, @at, @device, @koreaderDeviceId)
            ON CONFLICT (device_id, edition_id) DO UPDATE SET progress = excluded.progress, pushed_at = excluded.pushed_at,
                koreader_device = excluded.koreader_device, koreader_device_id = excluded.koreader_device_id");
    }

    public void SetSent(long deviceId, long editionId, string progress, long at)
    {
        Upsert(deviceId, editionId, progress, at, null, null, @"
            INSERT INTO koreader_last_push (device_id, edition_id, progress, pushed_at)
            VALUES (@deviceId, @editionId, @progress, @at)
            ON CONFLICT (device_id, edition_id) DO UPDATE SET progress = excluded.progress, pushed_at = excluded.pushed_at");
    }

    public void ClearLastPush(long deviceId, long editionId)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        ImportRepository.Execute(connection, null, "DELETE FROM koreader_last_push WHERE device_id = @deviceId AND edition_id = @editionId",
            ("@deviceId", deviceId), ("@editionId", editionId));
    }

    public EpubFileData GetEpub(long fileId)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteCommand select = connection.CreateCommand();
        select.CommandText = @"
            SELECT l.root_path, s.relative_path, s.sha256, r.entry_name
            FROM file f
            JOIN stored_file s ON s.id = f.stored_file_id
            JOIN library l ON l.id = s.library_id
            LEFT JOIN stored_file_resource r ON r.stored_file_id = s.id
            WHERE f.id = @fileId AND f.format = 'epub' AND l.type = 'books' AND s.missing_since IS NULL
            ORDER BY r.resource_index";
        select.Parameters.AddWithValue("@fileId", fileId);
        using SqliteDataReader reader = select.ExecuteReader();
        EpubFileData epub = null;
        while (reader.Read())
        {
            epub ??= new EpubFileData { LibraryRoot = reader.GetString(0), RelativePath = reader.GetString(1), Sha256 = reader.GetString(2) };
            if (!reader.IsDBNull(3))
            {
                epub.Chapters.Add(reader.GetString(3));
            }
        }
        return epub;
    }

    private void Upsert(long deviceId, long editionId, string progress, long at, string device, string koreaderDeviceId, string sql)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteCommand upsert = connection.CreateCommand();
        upsert.CommandText = sql;
        upsert.Parameters.AddWithValue("@deviceId", deviceId);
        upsert.Parameters.AddWithValue("@editionId", editionId);
        upsert.Parameters.AddWithValue("@progress", progress);
        upsert.Parameters.AddWithValue("@at", at);
        upsert.Parameters.AddWithValue("@device", (object)device ?? DBNull.Value);
        upsert.Parameters.AddWithValue("@koreaderDeviceId", (object)koreaderDeviceId ?? DBNull.Value);
        upsert.ExecuteNonQuery();
    }
}
