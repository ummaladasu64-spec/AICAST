using AICAST.Media.Contracts;
using AICAST.Media.Exceptions;
using AICAST.Media.Models;

namespace AICAST.Media.Services;

public sealed class MediaLibraryService(
    IMediaLibraryRepository repository,
    IMediaMetadataProbe metadataProbe,
    IVideoThumbnailGenerator thumbnailGenerator) : IMediaLibraryService
{
    private static readonly StringComparer PathComparer = OperatingSystem.IsWindows()
        ? StringComparer.OrdinalIgnoreCase
        : StringComparer.Ordinal;

    public Task InitializeAsync(CancellationToken cancellationToken = default) =>
        repository.InitializeAsync(cancellationToken);

    public Task<IReadOnlyList<MediaItem>> GetAsync(
        MediaFilter filter,
        CancellationToken cancellationToken = default) =>
        repository.GetAsync(filter, cancellationToken);

    public Task<IReadOnlyList<string>> GetCategoriesAsync(CancellationToken cancellationToken = default) =>
        repository.GetCategoriesAsync(cancellationToken);

    public async Task<MediaImportResult> ImportFilesAsync(
        IEnumerable<string> filePaths,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filePaths);

        var imported = 0;
        var skipped = 0;
        var errors = new List<MediaImportError>();
        var uniquePaths = new HashSet<string>(PathComparer);

        foreach (var requestedPath in filePaths)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (string.IsNullOrWhiteSpace(requestedPath))
            {
                errors.Add(new MediaImportError(requestedPath ?? string.Empty, "A file path is required."));
                continue;
            }

            string filePath;
            try
            {
                filePath = Path.GetFullPath(requestedPath);
            }
            catch (ArgumentException exception)
            {
                errors.Add(new MediaImportError(requestedPath, exception.Message));
                continue;
            }
            catch (NotSupportedException exception)
            {
                errors.Add(new MediaImportError(requestedPath, exception.Message));
                continue;
            }
            catch (IOException exception)
            {
                errors.Add(new MediaImportError(requestedPath, exception.Message));
                continue;
            }

            if (!uniquePaths.Add(filePath))
            {
                skipped++;
                continue;
            }

            if (!MediaFileTypes.TryGetKind(filePath, out var kind))
            {
                errors.Add(new MediaImportError(filePath, "Unsupported file type. Import JPG, JPEG, PNG, MP4, MOV, AVI, or MKV files."));
                continue;
            }

            if (!File.Exists(filePath))
            {
                errors.Add(new MediaImportError(filePath, "The file does not exist or is not accessible."));
                continue;
            }

            try
            {
                if (await repository.FindByPathAsync(filePath, cancellationToken).ConfigureAwait(false) is not null)
                {
                    skipped++;
                    continue;
                }

                var metadata = await metadataProbe.ReadAsync(filePath, kind, cancellationToken).ConfigureAwait(false);
                var fileInfo = new FileInfo(filePath);
                var thumbnailPath = kind == MediaKind.Image
                    ? filePath
                    : await thumbnailGenerator.CreateAsync(filePath, cancellationToken).ConfigureAwait(false);
                var item = new MediaItem(
                    Guid.NewGuid(),
                    filePath,
                    Path.GetFileNameWithoutExtension(filePath),
                    kind,
                    metadata.Format,
                    fileInfo.Length,
                    metadata.Duration,
                    metadata.Width,
                    metadata.Height,
                    metadata.FrameRate,
                    null,
                    DateTimeOffset.UtcNow,
                    false,
                    metadata.Warning,
                    thumbnailPath);

                await repository.AddAsync(item, cancellationToken).ConfigureAwait(false);
                imported++;
            }
            catch (MediaValidationException exception)
            {
                errors.Add(new MediaImportError(filePath, exception.Message));
            }
            catch (IOException exception)
            {
                errors.Add(new MediaImportError(filePath, $"Unable to read the file: {exception.Message}"));
            }
            catch (UnauthorizedAccessException exception)
            {
                errors.Add(new MediaImportError(filePath, $"Access was denied: {exception.Message}"));
            }
        }

        return new MediaImportResult(imported, skipped, errors);
    }

    public async Task<MediaImportResult> ImportFolderAsync(
        string folderPath,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(folderPath))
        {
            throw new ArgumentException("A folder path is required.", nameof(folderPath));
        }

        var fullPath = Path.GetFullPath(folderPath);
        if (!Directory.Exists(fullPath))
        {
            throw new DirectoryNotFoundException($"The selected folder does not exist: {fullPath}");
        }

        var files = Directory.EnumerateFiles(
                fullPath,
                "*",
                new EnumerationOptions
                {
                    RecurseSubdirectories = true,
                    IgnoreInaccessible = false,
                    ReturnSpecialDirectories = false
                })
            .Where(path => MediaFileTypes.TryGetKind(path, out _))
            .ToArray();

        return await ImportFilesAsync(files, cancellationToken).ConfigureAwait(false);
    }

    public async Task RenameAsync(Guid id, string displayName, CancellationToken cancellationToken = default)
    {
        var normalizedName = displayName?.Trim();
        if (string.IsNullOrWhiteSpace(normalizedName))
        {
            throw new MediaValidationException("A media title cannot be empty.");
        }

        if (normalizedName.Length > 200)
        {
            throw new MediaValidationException("A media title cannot exceed 200 characters.");
        }

        await repository.UpdateTitleAsync(id, normalizedName, cancellationToken).ConfigureAwait(false);
    }

    public async Task SetCategoryAsync(Guid id, string? category, CancellationToken cancellationToken = default)
    {
        var normalizedCategory = string.IsNullOrWhiteSpace(category) ? null : category.Trim();
        if (normalizedCategory?.Length > 100)
        {
            throw new MediaValidationException("A category name cannot exceed 100 characters.");
        }

        await repository.UpdateCategoryAsync(id, normalizedCategory, cancellationToken).ConfigureAwait(false);
    }

    public Task RemoveEntryAsync(Guid id, CancellationToken cancellationToken = default) =>
        repository.RemoveAsync(id, cancellationToken);

    public async Task<int> RefreshMissingStatusAsync(CancellationToken cancellationToken = default)
    {
        var items = await repository.GetAsync(
            new MediaFilter(IncludeMissing: true),
            cancellationToken).ConfigureAwait(false);

        var changedCount = 0;
        foreach (var item in items)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var isMissing = !File.Exists(item.FilePath);
            if (isMissing == item.IsMissing)
            {
                continue;
            }

            await repository.UpdateMissingAsync(item.Id, isMissing, cancellationToken).ConfigureAwait(false);
            changedCount++;
        }

        return changedCount;
    }
}
