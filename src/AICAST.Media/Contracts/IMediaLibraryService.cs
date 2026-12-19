using AICAST.Media.Models;

namespace AICAST.Media.Contracts;

public interface IMediaLibraryService
{
    Task InitializeAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<MediaItem>> GetAsync(
        MediaFilter filter,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<string>> GetCategoriesAsync(CancellationToken cancellationToken = default);

    Task<MediaImportResult> ImportFilesAsync(
        IEnumerable<string> filePaths,
        CancellationToken cancellationToken = default);

    Task<MediaImportResult> ImportFolderAsync(
        string folderPath,
        CancellationToken cancellationToken = default);

    Task RenameAsync(Guid id, string displayName, CancellationToken cancellationToken = default);

    Task SetCategoryAsync(Guid id, string? category, CancellationToken cancellationToken = default);

    Task RemoveEntryAsync(Guid id, CancellationToken cancellationToken = default);

    Task<int> RefreshMissingStatusAsync(CancellationToken cancellationToken = default);
}
