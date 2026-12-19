using System.Data.Common;
using System.Globalization;
using AICAST.Playlist.Contracts;
using AICAST.Playlist.Models;
using Microsoft.Data.Sqlite;
using PlaylistModel = AICAST.Playlist.Models.Playlist;

namespace AICAST.Database;

public sealed class SqlitePlaylistRepository(string databasePath) : IPlaylistRepository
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
            await using (var command = connection.CreateCommand())
            {
                command.CommandText = """
                    CREATE TABLE IF NOT EXISTS playlist_schema_migrations (
                        version INTEGER NOT NULL PRIMARY KEY,
                        applied_at_utc TEXT NOT NULL
                    );
                    """;
                await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }

            var appliedMigrations = await GetAppliedMigrationsAsync(connection, cancellationToken).ConfigureAwait(false);
            foreach (var migration in Migrations)
            {
                if (appliedMigrations.Contains(migration.Version))
                {
                    continue;
                }

                await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
                await using var command = connection.CreateCommand();
                command.Transaction = (SqliteTransaction)transaction;
                command.CommandText = "SELECT EXISTS(SELECT 1 FROM playlist_schema_migrations WHERE version = $version);";
                command.Parameters.AddWithValue("$version", migration.Version);
                var alreadyApplied = Convert.ToInt64(
                    await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false),
                    CultureInfo.InvariantCulture) != 0;
                if (alreadyApplied)
                {
                    await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
                    continue;
                }

                command.CommandText = migration.Sql;
                command.Parameters.Clear();
                await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                command.CommandText = "INSERT INTO playlist_schema_migrations (version, applied_at_utc) VALUES ($version, $appliedAtUtc);";
                command.Parameters.Clear();
                command.Parameters.AddWithValue("$version", migration.Version);
                command.Parameters.AddWithValue("$appliedAtUtc", DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
                await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            }

            _initialized = true;
        }
        finally
        {
            _initializationLock.Release();
        }
    }

    public async Task<IReadOnlyList<PlaylistModel>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
        await using var connection = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        var playlists = new List<PlaylistModel>();
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT id, name, created_at_utc, updated_at_utc, is_looping, repeat_count
                FROM playlists
                ORDER BY name COLLATE NOCASE, created_at_utc;
                """;
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                playlists.Add(ReadPlaylist(reader, []));
            }
        }

        for (var index = 0; index < playlists.Count; index++)
        {
            playlists[index] = await LoadItemsAsync(connection, playlists[index], cancellationToken).ConfigureAwait(false);
        }

        return playlists;
    }

    public async Task<PlaylistModel?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
        await using var connection = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        PlaylistModel? playlist;
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT id, name, created_at_utc, updated_at_utc, is_looping, repeat_count
                FROM playlists
                WHERE id = $id;
                """;
            command.Parameters.AddWithValue("$id", id.ToString("D"));
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            playlist = await reader.ReadAsync(cancellationToken).ConfigureAwait(false)
                ? ReadPlaylist(reader, [])
                : null;
        }

        return playlist is null
            ? null
            : await LoadItemsAsync(connection, playlist, cancellationToken).ConfigureAwait(false);
    }

    public async Task SaveAsync(PlaylistModel playlist, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(playlist);
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
        await using var connection = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        await using (var command = connection.CreateCommand())
        {
            command.Transaction = (SqliteTransaction)transaction;
            command.CommandText = """
                INSERT INTO playlists (id, name, created_at_utc, updated_at_utc, is_looping, repeat_count)
                VALUES ($id, $name, $createdAtUtc, $updatedAtUtc, $isLooping, $repeatCount)
                ON CONFLICT(id) DO UPDATE SET
                    name = excluded.name,
                    updated_at_utc = excluded.updated_at_utc,
                    is_looping = excluded.is_looping,
                    repeat_count = excluded.repeat_count;
                """;
            command.Parameters.AddWithValue("$id", playlist.Id.ToString("D"));
            command.Parameters.AddWithValue("$name", playlist.Name);
            command.Parameters.AddWithValue("$createdAtUtc", FormatDate(playlist.CreatedAtUtc));
            command.Parameters.AddWithValue("$updatedAtUtc", FormatDate(playlist.UpdatedAtUtc));
            command.Parameters.AddWithValue("$isLooping", playlist.IsLooping);
            command.Parameters.AddWithValue("$repeatCount", playlist.RepeatCount is { } repeatCount
                ? repeatCount
                : DBNull.Value);
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);

            command.CommandText = "DELETE FROM playlist_items WHERE playlist_id = $id;";
            command.Parameters.Clear();
            command.Parameters.AddWithValue("$id", playlist.Id.ToString("D"));
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        foreach (var item in playlist.Items.OrderBy(item => item.Position))
        {
            cancellationToken.ThrowIfCancellationRequested();
            await using var command = connection.CreateCommand();
            command.Transaction = (SqliteTransaction)transaction;
            command.CommandText = """
                INSERT INTO playlist_items (
                    id, playlist_id, media_id, position, display_name_snapshot, file_path_snapshot,
                    kind_snapshot, source_duration_ticks, file_size_bytes, width, height, frame_rate,
                    format, thumbnail_path, duration_override_ticks, transition, transition_duration_ticks,
                    is_missing
                ) VALUES (
                    $id, $playlistId, $mediaId, $position, $displayName, $filePath,
                    $kind, $sourceDurationTicks, $fileSizeBytes, $width, $height, $frameRate,
                    $format, $thumbnailPath, $durationOverrideTicks, $transition, $transitionDurationTicks,
                    $isMissing
                );
                """;
            AddItemParameters(command, playlist.Id, item);
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
        await using var connection = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM playlists WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id.ToString("D"));
        var deletedCount = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        if (deletedCount == 0)
        {
            throw new KeyNotFoundException($"Playlist {id} no longer exists.");
        }
    }

    private async Task<PlaylistModel> LoadItemsAsync(
        SqliteConnection connection,
        PlaylistModel playlist,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, media_id, position, display_name_snapshot, file_path_snapshot, kind_snapshot,
                   source_duration_ticks, file_size_bytes, width, height, frame_rate, format, thumbnail_path,
                   duration_override_ticks, transition, transition_duration_ticks, is_missing
            FROM playlist_items
            WHERE playlist_id = $playlistId
            ORDER BY position;
            """;
        command.Parameters.AddWithValue("$playlistId", playlist.Id.ToString("D"));
        var items = new List<PlaylistItem>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            items.Add(ReadPlaylistItem(reader));
        }

        return playlist with { Items = items };
    }

    private async Task<HashSet<int>> GetAppliedMigrationsAsync(
        SqliteConnection connection,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT version FROM playlist_schema_migrations;";
        var versions = new HashSet<int>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            versions.Add(reader.GetInt32(0));
        }

        return versions;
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
            Pooling = false,
            ForeignKeys = true
        }.ToString());

    private static void AddItemParameters(SqliteCommand command, Guid playlistId, PlaylistItem item)
    {
        command.Parameters.AddWithValue("$id", item.Id.ToString("D"));
        command.Parameters.AddWithValue("$playlistId", playlistId.ToString("D"));
        command.Parameters.AddWithValue("$mediaId", item.MediaId.ToString("D"));
        command.Parameters.AddWithValue("$position", item.Position);
        command.Parameters.AddWithValue("$displayName", item.DisplayNameSnapshot);
        command.Parameters.AddWithValue("$filePath", item.FilePathSnapshot);
        command.Parameters.AddWithValue("$kind", (int)item.KindSnapshot);
        command.Parameters.AddWithValue("$sourceDurationTicks", item.SourceDuration is { } sourceDuration
            ? sourceDuration.Ticks
            : DBNull.Value);
        command.Parameters.AddWithValue("$fileSizeBytes", item.FileSizeBytes);
        command.Parameters.AddWithValue("$width", item.Width is { } width ? width : DBNull.Value);
        command.Parameters.AddWithValue("$height", item.Height is { } height ? height : DBNull.Value);
        command.Parameters.AddWithValue("$frameRate", item.FrameRate is { } frameRate ? frameRate : DBNull.Value);
        command.Parameters.AddWithValue("$format", item.Format);
        command.Parameters.AddWithValue("$thumbnailPath", item.ThumbnailPath is { } thumbnail
            ? thumbnail
            : DBNull.Value);
        command.Parameters.AddWithValue("$durationOverrideTicks", item.DurationOverride is { } overrideDuration
            ? overrideDuration.Ticks
            : DBNull.Value);
        command.Parameters.AddWithValue("$transition", (int)item.Transition);
        command.Parameters.AddWithValue("$transitionDurationTicks", item.TransitionDuration.Ticks);
        command.Parameters.AddWithValue("$isMissing", item.IsMissing);
    }

    private static PlaylistModel ReadPlaylist(SqliteDataReader reader, IReadOnlyList<PlaylistItem> items) =>
        new(
            Guid.Parse(reader.GetString(0)),
            reader.GetString(1),
            ParseDate(reader.GetString(2)),
            ParseDate(reader.GetString(3)),
            reader.GetBoolean(4),
            reader.IsDBNull(5) ? null : reader.GetInt32(5),
            items);

    private static PlaylistItem ReadPlaylistItem(SqliteDataReader reader) =>
        new(
            Guid.Parse(reader.GetString(0)),
            Guid.Parse(reader.GetString(1)),
            reader.GetInt32(2),
            reader.GetString(3),
            reader.GetString(4),
            (Media.Models.MediaKind)reader.GetInt32(5),
            reader.IsDBNull(6) ? null : TimeSpan.FromTicks(reader.GetInt64(6)),
            reader.GetInt64(7),
            reader.IsDBNull(8) ? null : reader.GetInt32(8),
            reader.IsDBNull(9) ? null : reader.GetInt32(9),
            reader.IsDBNull(10) ? null : reader.GetDouble(10),
            reader.GetString(11),
            reader.IsDBNull(12) ? null : reader.GetString(12),
            reader.IsDBNull(13) ? null : TimeSpan.FromTicks(reader.GetInt64(13)),
            (PlaylistTransition)reader.GetInt32(14),
            TimeSpan.FromTicks(reader.GetInt64(15)),
            reader.GetBoolean(16));

    private static string FormatDate(DateTimeOffset value) =>
        value.ToString("O", CultureInfo.InvariantCulture);

    private static DateTimeOffset ParseDate(string value) =>
        DateTimeOffset.ParseExact(value, "O", CultureInfo.InvariantCulture, DateTimeStyles.None);

    private sealed record Migration(int Version, string Sql);

    private static readonly IReadOnlyList<Migration> Migrations =
    [
        new(
            1,
            """
            CREATE TABLE playlists (
                id TEXT NOT NULL PRIMARY KEY,
                name TEXT NOT NULL,
                created_at_utc TEXT NOT NULL,
                updated_at_utc TEXT NOT NULL,
                is_looping INTEGER NOT NULL,
                repeat_count INTEGER NULL
            );
            CREATE INDEX ix_playlists_name ON playlists(name COLLATE NOCASE);

            CREATE TABLE playlist_items (
                id TEXT NOT NULL PRIMARY KEY,
                playlist_id TEXT NOT NULL,
                media_id TEXT NOT NULL,
                position INTEGER NOT NULL,
                display_name_snapshot TEXT NOT NULL,
                file_path_snapshot TEXT NOT NULL,
                kind_snapshot INTEGER NOT NULL,
                source_duration_ticks INTEGER NULL,
                file_size_bytes INTEGER NOT NULL,
                width INTEGER NULL,
                height INTEGER NULL,
                frame_rate REAL NULL,
                format TEXT NOT NULL,
                thumbnail_path TEXT NULL,
                duration_override_ticks INTEGER NULL,
                transition INTEGER NOT NULL,
                transition_duration_ticks INTEGER NOT NULL,
                is_missing INTEGER NOT NULL,
                FOREIGN KEY (playlist_id) REFERENCES playlists(id) ON DELETE CASCADE,
                UNIQUE (playlist_id, position)
            );
            CREATE INDEX ix_playlist_items_media_id ON playlist_items(media_id);
            """)
    ];
}
