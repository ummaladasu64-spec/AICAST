using AICAST.Media.Models;

namespace AICAST.Media.Contracts;

public interface IMediaLibraryRepository
{
    Task InitializeAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<MediaItem>> GetAsync(
        MediaFilter filter,
        CancellationToken cancellationToken = default);

    Task<MediaItem?> FindByPathAsync(
        string filePath,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<string>> GetCategoriesAsync(CancellationToken cancellationToken = default);

    Task AddAsync(MediaItem item, CancellationToken cancellationToken = default);

    Task UpdateTitleAsync(Guid id, string displayName, CancellationToken cancellationToken = default);

    Task UpdateCategoryAsync(Guid id, string? category, CancellationToken cancellationToken = default);

    Task UpdateMissingAsync(Guid id, bool isMissing, CancellationToken cancellationToken = default);

    Task RemoveAsync(Guid id, CancellationToken cancellationToken = default);
}
