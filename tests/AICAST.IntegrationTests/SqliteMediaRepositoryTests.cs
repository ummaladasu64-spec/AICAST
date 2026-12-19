using AICAST.Database;
using AICAST.Media.Models;
using Xunit;

namespace AICAST.IntegrationTests;

public sealed class SqliteMediaRepositoryTests
{
    [Fact]
    public async Task PersistsMetadataAndAppliesSearchCategoryAndMissingFilters()
    {
        using var database = new TemporaryDatabase();
        var repository = new SqliteMediaRepository(database.DatabasePath);
        await repository.InitializeAsync();
        var sponsor = CreateItem("sponsor-banner.png", "North Sponsor");
        var replay = CreateItem("goal-replay.mp4", "Goal Replay", MediaKind.Video);
        var percentage = CreateItem("percentage-promo.mp4", "100% Offer", MediaKind.Video);
        await repository.AddAsync(sponsor);
        await repository.AddAsync(replay);
        await repository.AddAsync(percentage);

        await repository.UpdateCategoryAsync(sponsor.Id, "Sponsors");
        await repository.UpdateMissingAsync(replay.Id, true);

        var filtered = await repository.GetAsync(new MediaFilter(Category: "sponsors", IncludeMissing: false));
        var searched = await repository.GetAsync(new MediaFilter(SearchText: "goal", IncludeMissing: true));
        var availableOnly = await repository.GetAsync(new MediaFilter(IncludeMissing: false));
        var videos = await repository.GetAsync(new MediaFilter(Kind: MediaKind.Video));
        var literalPercent = await repository.GetAsync(new MediaFilter(SearchText: "%"));

        Assert.Equal(sponsor.Id, Assert.Single(filtered).Id);
        var persistedReplay = Assert.Single(searched);
        Assert.Equal(replay.Id, persistedReplay.Id);
        Assert.Equal(TimeSpan.FromSeconds(30), persistedReplay.Duration);
        Assert.Equal("Sponsors", Assert.Single(await repository.GetCategoriesAsync()));
        Assert.Contains(sponsor.Id, availableOnly.Select(item => item.Id));
        Assert.Equal(2, videos.Count);
        Assert.Equal("100% Offer", Assert.Single(literalPercent).DisplayName);
    }

    [Fact]
    public async Task RemovingEntryDoesNotTouchTheOriginalMediaFile()
    {
        using var database = new TemporaryDatabase();
        var mediaPath = Path.Combine(database.DirectoryPath, "source.png");
        await File.WriteAllBytesAsync(mediaPath, [1, 2, 3]);
        var repository = new SqliteMediaRepository(database.DatabasePath);
        await repository.AddAsync(CreateItem(mediaPath, "Source"));

        var item = Assert.Single(await repository.GetAsync(new MediaFilter()));
        await repository.RemoveAsync(item.Id);

        Assert.Empty(await repository.GetAsync(new MediaFilter()));
        Assert.True(File.Exists(mediaPath));
    }

    private static MediaItem CreateItem(string path, string name, MediaKind kind = MediaKind.Image) =>
        new(
            Guid.NewGuid(),
            Path.GetFullPath(path),
            name,
            kind,
            Path.GetExtension(path).TrimStart('.').ToUpperInvariant(),
            128,
            kind == MediaKind.Video ? TimeSpan.FromSeconds(30) : null,
            1920,
            1080,
            kind == MediaKind.Video ? 25 : null,
            null,
            DateTimeOffset.UtcNow,
            false,
            null,
            null);

    private sealed class TemporaryDatabase : IDisposable
    {
        public string DirectoryPath { get; } = Path.Combine(
            Path.GetTempPath(),
            $"aicast-sqlite-tests-{Guid.NewGuid():N}");

        public string DatabasePath => Path.Combine(DirectoryPath, "media.db");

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
