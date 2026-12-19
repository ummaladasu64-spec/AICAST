using System.Data.Common;
using System.Globalization;
using AICAST.Media.Contracts;
using AICAST.Media.Models;
using Microsoft.Data.Sqlite;

namespace AICAST.Database;

public sealed class SqliteMediaRepository(string databasePath) : IMediaLibraryRepository
{
    private readonly string _databasePath = Path.GetFullPath(databasePath);
    private readonly SemaphoreSlim _initializationLock = new(1, 1);
    private volatile bool _initialized;

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        if (_initialized)
        {
            return;
        }

        await _initializationLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_initialized)
            {
                return;
            }

            var directory = Path.GetDirectoryName(_databasePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            await using var connection = CreateConnection();
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            await using var command = connection.CreateCommand();
            command.CommandText =
                """
                PRAGMA journal_mode = WAL;
                CREATE TABLE IF NOT EXISTS media_items (
                    id TEXT NOT NULL PRIMARY KEY,
                    file_path TEXT NOT NULL COLLATE NOCASE UNIQUE,
                    display_name TEXT NOT NULL,
                    media_kind INTEGER NOT NULL,
                    format TEXT NOT NULL,
                    file_size_bytes INTEGER NOT NULL,
                    duration_ticks INTEGER NULL,
                    width INTEGER NULL,
                    height INTEGER NULL,
                    frame_rate REAL NULL,
                    category TEXT NULL,
                    imported_at_utc TEXT NOT NULL,
                    is_missing INTEGER NOT NULL,
                    metadata_warning TEXT NULL,
                    thumbnail_path TEXT NULL
                );
                CREATE INDEX IF NOT EXISTS ix_media_items_display_name
                    ON media_items(display_name COLLATE NOCASE);
                CREATE INDEX IF NOT EXISTS ix_media_items_category
                    ON media_items(category COLLATE NOCASE);
                CREATE INDEX IF NOT EXISTS ix_media_items_media_kind
                    ON media_items(media_kind);
                PRAGMA user_version = 1;
                """;
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            _initialized = true;
        }
        finally
        {
            _initializationLock.Release();
        }
    }

    public async Task<IReadOnlyList<MediaItem>> GetAsync(
        MediaFilter filter,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);

        var conditions = new List<string>();
        await using var connection = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();

        if (!string.IsNullOrWhiteSpace(filter.SearchText))
        {
            conditions.Add(
                "(display_name LIKE $search ESCAPE '\\' OR file_path LIKE $search ESCAPE '\\' OR category LIKE $search ESCAPE '\\')");
            command.Parameters.AddWithValue("$search", $"%{EscapeLike(filter.SearchText.Trim())}%");
        }

        if (!string.IsNullOrWhiteSpace(filter.Category))
        {
            conditions.Add("category = $category COLLATE NOCASE");
            command.Parameters.AddWithValue("$category", filter.Category.Trim());
        }

        if (filter.Kind is { } kind)
        {
            conditions.Add("media_kind = $kind");
            command.Parameters.AddWithValue("$kind", (int)kind);
        }

        if (!filter.IncludeMissing)
        {
            conditions.Add("is_missing = 0");
        }

        command.CommandText = $"""
            SELECT id, file_path, display_name, media_kind, format, file_size_bytes,
                   duration_ticks, width, height, frame_rate, category, imported_at_utc,
                   is_missing, metadata_warning, thumbnail_path
            FROM media_items
            {(conditions.Count == 0 ? string.Empty : $"WHERE {string.Join(" AND ", conditions)}")}
            ORDER BY display_name COLLATE NOCASE, imported_at_utc DESC;
            """;

        var items = new List<MediaItem>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            items.Add(ReadMediaItem(reader));
        }

        return items;
    }

    public async Task<MediaItem?> FindByPathAsync(
        string filePath,
        CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
        await using var connection = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, file_path, display_name, media_kind, format, file_size_bytes,
                   duration_ticks, width, height, frame_rate, category, imported_at_utc,
                   is_missing, metadata_warning, thumbnail_path
            FROM media_items
            WHERE file_path = $filePath COLLATE NOCASE;
            """;
        command.Parameters.AddWithValue("$filePath", filePath);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        return await reader.ReadAsync(cancellationToken).ConfigureAwait(false)
            ? ReadMediaItem(reader)
            : null;
    }

    public async Task<IReadOnlyList<string>> GetCategoriesAsync(CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
        await using var connection = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT MIN(category)
            FROM media_items
            WHERE category IS NOT NULL AND trim(category) <> ''
            GROUP BY category COLLATE NOCASE
            ORDER BY category COLLATE NOCASE;
            """;

        var categories = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            categories.Add(reader.GetString(0));
        }

        return categories;
    }

    public async Task AddAsync(MediaItem item, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(item);
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
        await using var connection = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO media_items (
                id, file_path, display_name, media_kind, format, file_size_bytes,
                duration_ticks, width, height, frame_rate, category, imported_at_utc,
                is_missing, metadata_warning, thumbnail_path
            ) VALUES (
                $id, $filePath, $displayName, $kind, $format, $fileSizeBytes,
                $durationTicks, $width, $height, $frameRate, $category, $importedAtUtc,
                $isMissing, $metadataWarning, $thumbnailPath
            );
            """;
        AddItemParameters(command, item);
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task UpdateTitleAsync(Guid id, string displayName, CancellationToken cancellationToken = default) =>
        ExecuteUpdateAsync(
            "UPDATE media_items SET display_name = $value WHERE id = $id;",
            id,
            "$value",
            displayName,
            cancellationToken);

    public Task UpdateCategoryAsync(Guid id, string? category, CancellationToken cancellationToken = default) =>
        ExecuteUpdateAsync(
            "UPDATE media_items SET category = $value WHERE id = $id;",
            id,
            "$value",
            category,
            cancellationToken);

    public Task UpdateMissingAsync(Guid id, bool isMissing, CancellationToken cancellationToken = default) =>
        ExecuteUpdateAsync(
            "UPDATE media_items SET is_missing = $value WHERE id = $id;",
            id,
            "$value",
            isMissing,
            cancellationToken);

    public async Task RemoveAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
        await using var connection = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM media_items WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id.ToString("D"));
        var removedCount = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        if (removedCount == 0)
        {
            throw new KeyNotFoundException($"Media entry {id} no longer exists in the library.");
        }
    }

    private async Task ExecuteUpdateAsync(
        string sql,
        Guid id,
        string valueParameter,
        object? value,
        CancellationToken cancellationToken)
    {
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
        await using var connection = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddWithValue("$id", id.ToString("D"));
        command.Parameters.AddWithValue(valueParameter, value ?? DBNull.Value);
        var updatedCount = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        if (updatedCount == 0)
        {
            throw new KeyNotFoundException($"Media entry {id} no longer exists in the library.");
        }
    }

    private async Task EnsureInitializedAsync(CancellationToken cancellationToken)
    {
        if (!_initialized)
        {
            await InitializeAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<SqliteConnection> OpenConnectionAsync(CancellationToken cancellationToken)
    {
        var connection = CreateConnection();
        try
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            return connection;
        }
        catch (Exception exception) when (
            exception is DbException or IOException or InvalidOperationException or OperationCanceledException)
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private SqliteConnection CreateConnection() =>
        new(new SqliteConnectionStringBuilder
        {
            DataSource = _databasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false
        }.ToString());

    private static void AddItemParameters(SqliteCommand command, MediaItem item)
    {
        command.Parameters.AddWithValue("$id", item.Id.ToString("D"));
        command.Parameters.AddWithValue("$filePath", item.FilePath);
        command.Parameters.AddWithValue("$displayName", item.DisplayName);
        command.Parameters.AddWithValue("$kind", (int)item.Kind);
        command.Parameters.AddWithValue("$format", item.Format);
        command.Parameters.AddWithValue("$fileSizeBytes", item.FileSizeBytes);
        command.Parameters.AddWithValue("$durationTicks", item.Duration is { } duration ? duration.Ticks : DBNull.Value);
        command.Parameters.AddWithValue("$width", item.Width is { } width ? width : DBNull.Value);
        command.Parameters.AddWithValue("$height", item.Height is { } height ? height : DBNull.Value);
        command.Parameters.AddWithValue("$frameRate", item.FrameRate is { } frameRate ? frameRate : DBNull.Value);
        command.Parameters.AddWithValue("$category", item.Category is { } category ? category : DBNull.Value);
        command.Parameters.AddWithValue("$importedAtUtc", item.ImportedAtUtc.ToString("O", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$isMissing", item.IsMissing);
        command.Parameters.AddWithValue("$metadataWarning", item.MetadataWarning is { } warning ? warning : DBNull.Value);
        command.Parameters.AddWithValue("$thumbnailPath", item.ThumbnailPath is { } thumbnail ? thumbnail : DBNull.Value);
    }

    private static MediaItem ReadMediaItem(SqliteDataReader reader) =>
        new(
            Guid.Parse(reader.GetString(0)),
            reader.GetString(1),
            reader.GetString(2),
            (MediaKind)reader.GetInt32(3),
            reader.GetString(4),
            reader.GetInt64(5),
            reader.IsDBNull(6) ? null : TimeSpan.FromTicks(reader.GetInt64(6)),
            reader.IsDBNull(7) ? null : reader.GetInt32(7),
            reader.IsDBNull(8) ? null : reader.GetInt32(8),
            reader.IsDBNull(9) ? null : reader.GetDouble(9),
            reader.IsDBNull(10) ? null : reader.GetString(10),
            DateTimeOffset.ParseExact(reader.GetString(11), "O", CultureInfo.InvariantCulture, DateTimeStyles.None),
            reader.GetBoolean(12),
            reader.IsDBNull(13) ? null : reader.GetString(13),
            reader.IsDBNull(14) ? null : reader.GetString(14));

    private static string EscapeLike(string value) =>
        value.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal);
}
