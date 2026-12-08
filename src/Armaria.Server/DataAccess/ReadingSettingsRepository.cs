using System;
using Microsoft.Data.Sqlite;
using Armaria.Server.DataAccess.Abstractions;
using Armaria.Server.DataAccess.Data;

namespace Armaria.Server.DataAccess;

// One row per app device; no row means the defaults.
public sealed class ReadingSettingsRepository : IReadingSettingsRepository
{
    private readonly ConnectionManager _connectionManager;

    public ReadingSettingsRepository(ConnectionManager connectionManager)
    {
        _connectionManager = connectionManager;
    }

    public ReadingSettingsData Get(long deviceId)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteCommand select = connection.CreateCommand();
        select.CommandText = @"
            SELECT theme, tint, font, size, spacing, margins, align, hyphenate, layout, spreads, animated,
                   show_time, show_percent, show_bar, pdf_layout, pdf_dark_pages, comic_direction, comic_layout,
                   comic_shift, updated_at
            FROM reading_settings WHERE device_id = @deviceId";
        select.Parameters.AddWithValue("@deviceId", deviceId);
        using SqliteDataReader reader = select.ExecuteReader();
        ReadingSettingsData settings = null;
        if (reader.Read())
        {
            settings = new ReadingSettingsData
            {
                DeviceId = deviceId,
                Theme = reader.IsDBNull(0) ? null : reader.GetString(0),
                Tint = reader.GetInt32(1),
                Font = reader.GetString(2),
                Size = reader.GetInt32(3),
                Spacing = reader.GetString(4),
                Margins = reader.GetString(5),
                Align = reader.GetString(6),
                Hyphenate = reader.GetBoolean(7),
                Layout = reader.GetString(8),
                Spreads = reader.GetBoolean(9),
                Animated = reader.GetBoolean(10),
                ShowTime = reader.GetBoolean(11),
                ShowPercent = reader.GetBoolean(12),
                ShowBar = reader.GetBoolean(13),
                PdfLayout = reader.GetString(14),
                PdfDarkPages = reader.GetBoolean(15),
                ComicDirection = reader.GetString(16),
                ComicLayout = reader.GetString(17),
                ComicShift = reader.GetBoolean(18),
                UpdatedAt = reader.GetInt64(19),
            };
        }
        return settings;
    }

    public void Save(ReadingSettingsData settings)
    {
        using SqliteConnection connection = _connectionManager.CreateConnection();
        using SqliteCommand upsert = connection.CreateCommand();
        upsert.CommandText = @"
            INSERT INTO reading_settings (device_id, theme, tint, font, size, spacing, margins, align, hyphenate,
                layout, spreads, animated, show_time, show_percent, show_bar, pdf_layout, pdf_dark_pages,
                comic_direction, comic_layout, comic_shift, updated_at)
            VALUES (@deviceId, @theme, @tint, @font, @size, @spacing, @margins, @align, @hyphenate,
                @layout, @spreads, @animated, @showTime, @showPercent, @showBar, @pdfLayout, @pdfDarkPages,
                @comicDirection, @comicLayout, @comicShift, @updatedAt)
            ON CONFLICT (device_id) DO UPDATE SET
                theme = excluded.theme, tint = excluded.tint, font = excluded.font, size = excluded.size,
                spacing = excluded.spacing, margins = excluded.margins, align = excluded.align,
                hyphenate = excluded.hyphenate, layout = excluded.layout, spreads = excluded.spreads,
                animated = excluded.animated, show_time = excluded.show_time,
                show_percent = excluded.show_percent, show_bar = excluded.show_bar,
                pdf_layout = excluded.pdf_layout, pdf_dark_pages = excluded.pdf_dark_pages,
                comic_direction = excluded.comic_direction, comic_layout = excluded.comic_layout,
                comic_shift = excluded.comic_shift, updated_at = excluded.updated_at";
        upsert.Parameters.AddWithValue("@deviceId", settings.DeviceId);
        upsert.Parameters.AddWithValue("@theme", (object)settings.Theme ?? DBNull.Value);
        upsert.Parameters.AddWithValue("@tint", settings.Tint);
        upsert.Parameters.AddWithValue("@font", settings.Font);
        upsert.Parameters.AddWithValue("@size", settings.Size);
        upsert.Parameters.AddWithValue("@spacing", settings.Spacing);
        upsert.Parameters.AddWithValue("@margins", settings.Margins);
        upsert.Parameters.AddWithValue("@align", settings.Align);
        upsert.Parameters.AddWithValue("@hyphenate", settings.Hyphenate);
        upsert.Parameters.AddWithValue("@layout", settings.Layout);
        upsert.Parameters.AddWithValue("@spreads", settings.Spreads);
        upsert.Parameters.AddWithValue("@animated", settings.Animated);
        upsert.Parameters.AddWithValue("@showTime", settings.ShowTime);
        upsert.Parameters.AddWithValue("@showPercent", settings.ShowPercent);
        upsert.Parameters.AddWithValue("@showBar", settings.ShowBar);
        upsert.Parameters.AddWithValue("@pdfLayout", settings.PdfLayout);
        upsert.Parameters.AddWithValue("@pdfDarkPages", settings.PdfDarkPages);
        upsert.Parameters.AddWithValue("@comicDirection", settings.ComicDirection);
        upsert.Parameters.AddWithValue("@comicLayout", settings.ComicLayout);
        upsert.Parameters.AddWithValue("@comicShift", settings.ComicShift);
        upsert.Parameters.AddWithValue("@updatedAt", settings.UpdatedAt);
        upsert.ExecuteNonQuery();
    }
}
