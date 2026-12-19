using AICAST.Media.Contracts;
using AICAST.Media.Exceptions;
using AICAST.Media.Models;
using AICAST.Media.Services;
using Xunit;

namespace AICAST.UnitTests;

public sealed class MediaLibraryServiceTests
{
    [Fact]
    public async Task ImportFiles_AddsSupportedFilesAndSkipsDuplicates()
    {
        using var directory = new TemporaryDirectory();
        var imagePath = directory.CreateFile("match-poster.png");
        var unsupportedPath = directory.CreateFile("notes.txt");
        var repository = new InMemoryMediaRepository();
        var service = CreateService(repository);

        var result = await service.ImportFilesAsync([imagePath, imagePath, unsupportedPath]);

        Assert.Equal(1, result.ImportedCount);
        Assert.Equal(1, result.SkippedCount);
        Assert.Single(result.Errors);
        Assert.Equal("match-poster", Assert.Single(await repository.GetAsync(new MediaFilter())).DisplayName);
    }

    [Fact]
    public async Task ImportFolder_RecursivelyImportsSupportedMediaOnly()
    {
        using var directory = new TemporaryDirectory();
        var mediaFolder = Directory.CreateDirectory(Path.Combine(directory.Path, "event"));
        var nestedFolder = Directory.CreateDirectory(Path.Combine(mediaFolder.FullName, "sponsors"));
        File.WriteAllBytes(Path.Combine(mediaFolder.FullName, "intro.mp4"), [1, 2, 3]);
        File.WriteAllBytes(Path.Combine(nestedFolder.FullName, "logo.jpg"), [4, 5, 6]);
        File.WriteAllText(Path.Combine(nestedFolder.FullName, "readme.txt"), "not media");

        var repository = new InMemoryMediaRepository();
        var service = CreateService(repository);
        var result = await service.ImportFolderAsync(mediaFolder.FullName);

        Assert.Equal(2, result.ImportedCount);
        Assert.Empty(result.Errors);
        Assert.Equal(2, (await service.GetAsync(new MediaFilter())).Count);
    }

    [Fact]
    public async Task RenameAndCategoryUpdateChangeOnlyLibraryMetadata()
    {
        using var directory = new TemporaryDirectory();
        var filePath = directory.CreateFile("source.png");
        var repository = new InMemoryMediaRepository();
        var service = CreateService(repository);
        var imported = await service.ImportFilesAsync([filePath]);
        var item = Assert.Single(await service.GetAsync(new MediaFilter()));

        await service.RenameAsync(item.Id, "  Sponsor artwork  ");
        await service.SetCategoryAsync(item.Id, "  Sponsors ");
        var updated = Assert.Single(await service.GetAsync(new MediaFilter()));

        Assert.Equal(1, imported.ImportedCount);
        Assert.Equal("Sponsor artwork", updated.DisplayName);
        Assert.Equal("Sponsors", updated.Category);
        Assert.True(File.Exists(filePath));
        await Assert.ThrowsAsync<MediaValidationException>(() => service.RenameAsync(item.Id, "  "));
    }

    [Fact]
    public async Task RefreshMissingStatusMarksUnavailableSource()
    {
        using var directory = new TemporaryDirectory();
        var filePath = directory.CreateFile("logo.png");
        var repository = new InMemoryMediaRepository();
        var service = CreateService(repository);
        await service.ImportFilesAsync([filePath]);
        File.Delete(filePath);

        var changedCount = await service.RefreshMissingStatusAsync();

        Assert.Equal(1, changedCount);
        Assert.True(Assert.Single(await service.GetAsync(new MediaFilter())).IsMissing);
    }

    private static MediaLibraryService CreateService(InMemoryMediaRepository repository) =>
        new(repository, new StubMetadataProbe(), new StubThumbnailGenerator());

    private sealed class StubMetadataProbe : IMediaMetadataProbe
    {
        public Task<MediaMetadata> ReadAsync(
            string filePath,
            MediaKind kind,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new MediaMetadata(
                Path.GetExtension(filePath).TrimStart('.').ToUpperInvariant(),
                kind == MediaKind.Video ? TimeSpan.FromSeconds(30) : null,
                1920,
                1080,
                kind == MediaKind.Video ? 25 : null,
                null));
    }

    private sealed class StubThumbnailGenerator : IVideoThumbnailGenerator
    {
        public Task<string?> CreateAsync(string filePath, CancellationToken cancellationToken = default) =>
            Task.FromResult<string?>(null);
    }

    private sealed class InMemoryMediaRepository : IMediaLibraryRepository
    {
        private readonly List<MediaItem> _items = [];

        public Task InitializeAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<IReadOnlyList<MediaItem>> GetAsync(
            MediaFilter filter,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<MediaItem>>(_items.ToArray());

        public Task<MediaItem?> FindByPathAsync(
            string filePath,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(_items.FirstOrDefault(item =>
                string.Equals(item.FilePath, filePath, StringComparison.Ordinal)));

        public Task<IReadOnlyList<string>> GetCategoriesAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<string>>(
                _items.Where(item => item.Category is not null).Select(item => item.Category!).Distinct().ToArray());

        public Task AddAsync(MediaItem item, CancellationToken cancellationToken = default)
        {
            _items.Add(item);
            return Task.CompletedTask;
        }

        public Task UpdateTitleAsync(Guid id, string displayName, CancellationToken cancellationToken = default)
        {
            Replace(id, item => item with { DisplayName = displayName });
            return Task.CompletedTask;
        }

        public Task UpdateCategoryAsync(Guid id, string? category, CancellationToken cancellationToken = default)
        {
            Replace(id, item => item with { Category = category });
            return Task.CompletedTask;
        }

        public Task UpdateMissingAsync(Guid id, bool isMissing, CancellationToken cancellationToken = default)
        {
            Replace(id, item => item with { IsMissing = isMissing });
            return Task.CompletedTask;
        }

        public Task RemoveAsync(Guid id, CancellationToken cancellationToken = default)
        {
            _items.RemoveAll(item => item.Id == id);
            return Task.CompletedTask;
        }

        private void Replace(Guid id, Func<MediaItem, MediaItem> update)
        {
            var index = _items.FindIndex(item => item.Id == id);
            if (index < 0)
            {
                throw new KeyNotFoundException();
            }

            _items[index] = update(_items[index]);
        }
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(),
            $"aicast-tests-{Guid.NewGuid():N}");

        public TemporaryDirectory()
        {
            Directory.CreateDirectory(Path);
        }

        public string CreateFile(string name)
        {
            var filePath = System.IO.Path.Combine(Path, name);
            File.WriteAllBytes(filePath, [1, 2, 3]);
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
