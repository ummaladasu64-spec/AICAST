using AICAST.Database;
using AICAST.Media.Models;
using AICAST.Playlist.Models;
using AICAST.Playlist.Services;
using Microsoft.Data.Sqlite;
using Xunit;
using PlaylistModel = AICAST.Playlist.Models.Playlist;

namespace AICAST.IntegrationTests;

public sealed class SqlitePlaylistRepositoryTests
{
    [Fact]
    public async Task MigrationsAreIdempotentAndPlaylistOrderAndDuplicateReferencesPersist()
    {
        using var database = new TemporaryDatabase();
        var repository = new SqlitePlaylistRepository(database.DatabasePath);
        await repository.InitializeAsync();
        await repository.InitializeAsync();
        var playlist = CreatePlaylist();
        var firstItem = CreateItem(playlist.Id, Guid.NewGuid(), 0, "Opening video");
        var duplicateReference = CreateItem(playlist.Id, firstItem.MediaId, 1, "Opening video duplicate");
        var reorderedItem = CreateItem(playlist.Id, Guid.NewGuid(), 2, "Sponsor image");
        await repository.SaveAsync(playlist with { Items = [firstItem, duplicateReference, reorderedItem] });
        await repository.SaveAsync(playlist with
        {
            IsLooping = true,
            RepeatCount = 3,
            Items = [reorderedItem with { Position = 0 }, firstItem with { Position = 1 }, duplicateReference with { Position = 2 }]
        });

        var reopenedRepository = new SqlitePlaylistRepository(database.DatabasePath);
        var loaded = await reopenedRepository.GetByIdAsync(playlist.Id);

        Assert.NotNull(loaded);
        Assert.True(loaded.IsLooping);
        Assert.Equal(3, loaded.RepeatCount);
        Assert.Equal(["Sponsor image", "Opening video", "Opening video duplicate"], loaded.Items.Select(item => item.DisplayNameSnapshot));
        Assert.Equal(loaded.Items[1].MediaId, loaded.Items[2].MediaId);
        Assert.NotEqual(loaded.Items[1].Id, loaded.Items[2].Id);

        await using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = database.DatabasePath,
            Pooling = false,
            ForeignKeys = true
        }.ToString());
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM playlist_schema_migrations;";
        Assert.Equal(1L, (long)(await command.ExecuteScalarAsync())!);
    }

    [Fact]
    public async Task FailedSaveRollsBackPlaylistAndItemsAsOneTransaction()
    {
        using var database = new TemporaryDatabase();
        var repository = new SqlitePlaylistRepository(database.DatabasePath);
        await repository.InitializeAsync();
        var playlist = CreatePlaylist();
        var originalItem = CreateItem(playlist.Id, Guid.NewGuid(), 0, "Original");
        await repository.SaveAsync(playlist with { Items = [originalItem] });
        var invalidItem = CreateItem(playlist.Id, Guid.NewGuid(), 0, "Conflicting position");

        await Assert.ThrowsAsync<SqliteException>(() =>
            repository.SaveAsync(playlist with
            {
                Name = "Partial update must roll back",
                Items = [originalItem with { Position = 0 }, invalidItem with { Position = 0 }]
            }));

        var reloaded = await repository.GetByIdAsync(playlist.Id);
        Assert.NotNull(reloaded);
        Assert.Equal("Test playlist", reloaded.Name);
        Assert.Equal("Original", Assert.Single(reloaded.Items).DisplayNameSnapshot);
    }

    [Fact]
    public async Task DeletingPlaylistRemovesItsItemsButKeepsOtherPlaylists()
    {
        using var database = new TemporaryDatabase();
        var repository = new SqlitePlaylistRepository(database.DatabasePath);
        await repository.InitializeAsync();
        var first = CreatePlaylist();
        var second = CreatePlaylist("Keep this");
        await repository.SaveAsync(first with { Items = [CreateItem(first.Id, Guid.NewGuid(), 0, "Entry")] });
        await repository.SaveAsync(second);

        await repository.DeleteAsync(first.Id);

        Assert.Null(await repository.GetByIdAsync(first.Id));
        Assert.Equal(second.Id, Assert.Single(await repository.GetAllAsync()).Id);
    }

    [Fact]
    public async Task PlaylistMigrationsShareMediaDatabaseAndRetainReferenceAfterMediaRemoval()
    {
        using var database = new TemporaryDatabase();
        var mediaPath = Path.Combine(database.DirectoryPath, "source.mp4");
        await File.WriteAllBytesAsync(mediaPath, [1, 2, 3]);
        var mediaRepository = new SqliteMediaRepository(database.DatabasePath);
        await mediaRepository.InitializeAsync();
        var media = new MediaItem(
            Guid.NewGuid(),
            mediaPath,
            "Source clip",
            MediaKind.Video,
            "MP4",
            3,
            TimeSpan.FromSeconds(10),
            1280,
            720,
            25,
            null,
            DateTimeOffset.UtcNow,
            false,
            null,
            null);
        await mediaRepository.AddAsync(media);

        var playlistRepository = new SqlitePlaylistRepository(database.DatabasePath);
        var playlistService = new PlaylistService(playlistRepository, mediaRepository);
        await playlistService.InitializeAsync();
        var playlist = await playlistService.CreateAsync("Shared database");
        await playlistService.AddMediaAsync(playlist.Id, [media.Id]);
        await mediaRepository.RemoveAsync(media.Id);

        var persistedPlaylist = await playlistService.GetByIdAsync(playlist.Id);

        Assert.NotNull(persistedPlaylist);
        var retainedReference = Assert.Single(persistedPlaylist.Items);
        Assert.Equal(media.Id, retainedReference.MediaId);
        Assert.True(retainedReference.IsMissing);
        await using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = database.DatabasePath,
            Pooling = false
        }.ToString());
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA user_version;";
        Assert.Equal(1L, (long)(await command.ExecuteScalarAsync())!);
    }

    private static PlaylistModel CreatePlaylist(string name = "Test playlist")
    {
        var now = DateTimeOffset.UtcNow;
        return new PlaylistModel(Guid.NewGuid(), name, now, now, false, 1, []);
    }

    private static PlaylistItem CreateItem(Guid playlistId, Guid mediaId, int position, string name) =>
        new(
            Guid.NewGuid(),
            mediaId,
            position,
            name,
            $"/media/{name}.mp4",
            AICAST.Media.Models.MediaKind.Video,
            TimeSpan.FromSeconds(10),
            100,
            1280,
            720,
            25,
            "MP4",
            null,
            null,
            PlaylistTransition.Cut,
            TimeSpan.Zero,
            false);

    private sealed class TemporaryDatabase : IDisposable
    {
        public string DirectoryPath { get; } = Path.Combine(
            Path.GetTempPath(),
            $"aicast-playlist-sqlite-tests-{Guid.NewGuid():N}");

        public string DatabasePath => Path.Combine(DirectoryPath, "aicast.db");

        public TemporaryDatabase()
        {
            Directory.CreateDirectory(DirectoryPath);
        }

        public void Dispose()
        {
            if (Directory.Exists(DirectoryPath))
            {
                Directory.Delete(DirectoryPath, recursive: true);
            }
        }
    }
}
