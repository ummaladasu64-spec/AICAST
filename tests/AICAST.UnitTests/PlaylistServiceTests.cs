using AICAST.Media.Contracts;
using AICAST.Media.Models;
using AICAST.Playlist.Contracts;
using AICAST.Playlist.Exceptions;
using AICAST.Playlist.Models;
using AICAST.Playlist.Services;
using System.Text.Json;
using Xunit;
using PlaylistModel = AICAST.Playlist.Models.Playlist;

namespace AICAST.UnitTests;

public sealed class PlaylistServiceTests
{
    [Fact]
    public async Task CreateRenameAndDeleteManageIndependentPlaylists()
    {
        var repository = new InMemoryPlaylistRepository();
        var service = new PlaylistService(repository, new InMemoryMediaRepository([]));
        var first = await service.CreateAsync("First");
        var second = await service.CreateAsync("Second");

        var renamed = await service.RenameAsync(first.Id, "Renamed");
        await service.DeleteAsync(second.Id);
        var remaining = Assert.Single(await service.GetAllAsync());

        Assert.Equal("Renamed", renamed.Name);
        Assert.Equal(first.Id, remaining.Id);
        await Assert.ThrowsAsync<PlaylistValidationException>(() => service.CreateAsync("  "));
    }

    [Fact]
    public async Task PlaylistOperationsPreserveDuplicateMediaAndReorderItems()
    {
        using var directory = new TemporaryDirectory();
        var media = CreateMedia(directory.CreateFile("clip.mp4"), MediaKind.Video);
        var repository = new InMemoryPlaylistRepository();
        var service = new PlaylistService(repository, new InMemoryMediaRepository([media]));

        var playlist = await service.CreateAsync("  Match breaks  ");
        var added = await service.AddMediaAsync(playlist.Id, [media.Id, media.Id]);

        Assert.Equal("Match breaks", added.Name);
        Assert.Equal(2, added.Items.Count);
        Assert.NotEqual(added.Items[0].Id, added.Items[1].Id);
        Assert.Equal(added.Items[0].MediaId, added.Items[1].MediaId);

        var moved = await service.MoveItemAsync(playlist.Id, added.Items[1].Id, 0);
        Assert.Equal(added.Items[1].Id, moved.Items[0].Id);
        Assert.Equal(0, moved.Items[0].Position);

        var removed = await service.RemoveItemAsync(playlist.Id, moved.Items[0].Id);
        var remaining = Assert.Single(removed.Items);
        Assert.Equal(added.Items[0].MediaId, remaining.MediaId);
        Assert.Equal(0, remaining.Position);
    }

    [Fact]
    public async Task DuplicateAndPlaybackSettingsArePersisted()
    {
        using var directory = new TemporaryDirectory();
        var media = CreateMedia(directory.CreateFile("spot.mp4"), MediaKind.Video, TimeSpan.FromSeconds(20));
        var repository = new InMemoryPlaylistRepository();
        var service = new PlaylistService(repository, new InMemoryMediaRepository([media]));
        var playlist = await service.CreateAsync("Match");
        var added = await service.AddMediaAsync(playlist.Id, [media.Id]);

        var configured = await service.UpdateItemSettingsAsync(
            playlist.Id,
            added.Items[0].Id,
            TimeSpan.FromSeconds(8),
            PlaylistTransition.Fade,
            TimeSpan.FromMilliseconds(500));
        configured = await service.UpdateSettingsAsync(configured.Id, isLooping: true, repeatCount: 3);
        var duplicate = await service.DuplicateAsync(configured.Id);

        Assert.True(duplicate.IsLooping);
        Assert.Equal(3, duplicate.RepeatCount);
        Assert.Equal(TimeSpan.FromSeconds(8), Assert.Single(duplicate.Items).DurationOverride);
        Assert.Equal(PlaylistTransition.Fade, duplicate.Items[0].Transition);
        Assert.NotEqual(configured.Id, duplicate.Id);
        Assert.NotEqual(configured.Items[0].Id, duplicate.Items[0].Id);
        await Assert.ThrowsAsync<PlaylistValidationException>(() =>
            service.UpdateItemSettingsAsync(
                playlist.Id,
                added.Items[0].Id,
                TimeSpan.Zero,
                PlaylistTransition.Cut,
                TimeSpan.Zero));
        await Assert.ThrowsAsync<PlaylistValidationException>(() =>
            service.UpdateSettingsAsync(playlist.Id, isLooping: false, repeatCount: 4));
    }

    [Fact]
    public async Task PlaylistRuntimeAccountsForIncomingFadeOverlap()
    {
        using var directory = new TemporaryDirectory();
        var firstMedia = CreateMedia(directory.CreateFile("first.mp4"), MediaKind.Video, TimeSpan.FromSeconds(10));
        var secondMedia = CreateMedia(directory.CreateFile("second.mp4"), MediaKind.Video, TimeSpan.FromSeconds(20));
        var service = new PlaylistService(
            new InMemoryPlaylistRepository(),
            new InMemoryMediaRepository([firstMedia, secondMedia]));
        var playlist = await service.CreateAsync("Transitions");
        var withMedia = await service.AddMediaAsync(playlist.Id, [firstMedia.Id, secondMedia.Id]);

        var updated = await service.UpdateItemSettingsAsync(
            playlist.Id,
            withMedia.Items[1].Id,
            null,
            PlaylistTransition.Fade,
            TimeSpan.FromSeconds(2));

        Assert.Equal(TimeSpan.FromSeconds(28), updated.TotalDuration);
        await Assert.ThrowsAsync<PlaylistValidationException>(() =>
            service.UpdateItemSettingsAsync(
                playlist.Id,
                withMedia.Items[1].Id,
                TimeSpan.FromSeconds(1),
                PlaylistTransition.Fade,
                TimeSpan.FromSeconds(2)));
    }

    [Fact]
    public async Task ExportImportPreservesOrderAndReportsUnavailableMedia()
    {
        using var directory = new TemporaryDirectory();
        var mediaPath = directory.CreateFile("welcome.mp4");
        var media = CreateMedia(mediaPath, MediaKind.Video, TimeSpan.FromSeconds(12));
        var mediaRepository = new InMemoryMediaRepository([media]);
        var playlistRepository = new InMemoryPlaylistRepository();
        var service = new PlaylistService(playlistRepository, mediaRepository);
        var playlist = await service.CreateAsync("Opening");
        var added = await service.AddMediaAsync(playlist.Id, [media.Id, media.Id]);
        await service.MoveItemAsync(playlist.Id, added.Items[1].Id, 0);
        await service.UpdateSettingsAsync(playlist.Id, isLooping: true, repeatCount: 3);
        var exportPath = Path.Combine(directory.Path, "opening.aicast-playlist.json");
        await service.ExportAsync(playlist.Id, exportPath);
        File.Delete(mediaPath);
        mediaRepository.Remove(media.Id);

        var imported = await service.ImportAsync(exportPath);

        Assert.Equal(2, imported.Playlist.Items.Count);
        Assert.Equal(added.Items[1].DisplayNameSnapshot, imported.Playlist.Items[0].DisplayNameSnapshot);
        Assert.Equal(media.Id, imported.Playlist.Items[0].MediaId);
        Assert.True(imported.Playlist.IsLooping);
        Assert.Equal(3, imported.Playlist.RepeatCount);
        Assert.All(imported.Playlist.Items, item => Assert.True(item.IsMissing));
        Assert.Equal(2, imported.Warnings.Count);
        Assert.NotEqual(playlist.Id, imported.Playlist.Id);
    }

    [Fact]
    public async Task ImportRejectsUnsupportedSchemaWithoutCreatingPlaylist()
    {
        using var directory = new TemporaryDirectory();
        var filePath = Path.Combine(directory.Path, "unsupported.json");
        await File.WriteAllTextAsync(filePath, """{"schemaVersion":99,"id":"00000000-0000-0000-0000-000000000001","name":"Bad","isLooping":false,"repeatCount":1,"items":[]}""");
        var repository = new InMemoryPlaylistRepository();
        var service = new PlaylistService(repository, new InMemoryMediaRepository([]));

        await Assert.ThrowsAsync<PlaylistImportException>(() => service.ImportAsync(filePath));
        Assert.Empty(await repository.GetAllAsync());
    }

    [Fact]
    public async Task ImportRejectsRelativeMediaPathBeforeSaving()
    {
        using var directory = new TemporaryDirectory();
        var filePath = Path.Combine(directory.Path, "relative-path.json");
        var transfer = new PlaylistTransferDocument(
            1,
            Guid.NewGuid(),
            "Invalid path",
            false,
            1,
            [
                new PlaylistTransferItem(
                    Guid.NewGuid(),
                    "Clip",
                    "media/clip.mp4",
                    (int)MediaKind.Video,
                    "MP4",
                    128,
                    1000,
                    1920,
                    1080,
                    25,
                    null,
                    null,
                    (int)PlaylistTransition.Cut,
                    0)
            ]);
        await File.WriteAllTextAsync(filePath, JsonSerializer.Serialize(transfer));
        var repository = new InMemoryPlaylistRepository();
        var service = new PlaylistService(repository, new InMemoryMediaRepository([]));

        await Assert.ThrowsAsync<PlaylistImportException>(() => service.ImportAsync(filePath));
        Assert.Empty(await repository.GetAllAsync());
    }

    private static MediaItem CreateMedia(string path, MediaKind kind, TimeSpan? duration = null) =>
        new(
            Guid.NewGuid(),
            path,
            Path.GetFileNameWithoutExtension(path),
            kind,
            Path.GetExtension(path).TrimStart('.').ToUpperInvariant(),
            512,
            duration,
            1920,
            1080,
            kind == MediaKind.Video ? 25 : null,
            null,
            DateTimeOffset.UtcNow,
            false,
            null,
            null);

    private sealed class InMemoryPlaylistRepository : IPlaylistRepository
    {
        private readonly Dictionary<Guid, PlaylistModel> _playlists = [];

        public Task InitializeAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<IReadOnlyList<PlaylistModel>> GetAllAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<PlaylistModel>>(_playlists.Values.ToArray());

        public Task<PlaylistModel?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult(_playlists.GetValueOrDefault(id));

        public Task SaveAsync(PlaylistModel playlist, CancellationToken cancellationToken = default)
        {
            _playlists[playlist.Id] = playlist;
            return Task.CompletedTask;
        }

        public Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
        {
            if (!_playlists.Remove(id))
            {
                throw new KeyNotFoundException();
            }

            return Task.CompletedTask;
        }
    }

    private sealed class InMemoryMediaRepository(IReadOnlyCollection<MediaItem> initialMedia) : IMediaLibraryRepository
    {
        private readonly Dictionary<Guid, MediaItem> _media = initialMedia.ToDictionary(item => item.Id);

        public Task InitializeAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<IReadOnlyList<MediaItem>> GetAsync(
            MediaFilter filter,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<MediaItem>>(_media.Values.ToArray());

        public Task<MediaItem?> FindByPathAsync(
            string filePath,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(_media.Values.FirstOrDefault(item =>
                string.Equals(item.FilePath, filePath, StringComparison.Ordinal)));

        public Task<IReadOnlyList<string>> GetCategoriesAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<string>>([]);

        public Task AddAsync(MediaItem item, CancellationToken cancellationToken = default)
        {
            _media[item.Id] = item;
            return Task.CompletedTask;
        }

        public Task UpdateTitleAsync(Guid id, string displayName, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task UpdateCategoryAsync(Guid id, string? category, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task UpdateMissingAsync(Guid id, bool isMissing, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task RemoveAsync(Guid id, CancellationToken cancellationToken = default)
        {
            _media.Remove(id);
            return Task.CompletedTask;
        }

        public void Remove(Guid id) => _media.Remove(id);
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(),
            $"aicast-playlist-tests-{Guid.NewGuid():N}");

        public TemporaryDirectory()
        {
            Directory.CreateDirectory(Path);
        }

        public string CreateFile(string name)
        {
            var filePath = System.IO.Path.Combine(Path, name);
            File.WriteAllBytes(filePath, [0, 1, 2]);
            return filePath;
        }

        public void Dispose()
        {
            if (Directory.Exists(Path))
            {
                Directory.Delete(Path, recursive: true);
            }
        }
    }
}
