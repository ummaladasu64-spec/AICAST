using System.Text.Json;
using System.Text.Json.Serialization;
using AICAST.Media.Contracts;
using AICAST.Media.Models;
using AICAST.Playlist.Contracts;
using AICAST.Playlist.Exceptions;
using AICAST.Playlist.Models;
using PlaylistModel = AICAST.Playlist.Models.Playlist;

namespace AICAST.Playlist.Services;

public sealed class PlaylistService(
    IPlaylistRepository repository,
    IMediaLibraryRepository mediaRepository) : IPlaylistService
{
    private const int CurrentSchemaVersion = 1;
    private const int MaximumImportSizeBytes = 64 * 1024 * 1024;
    private const int MaximumPlaylistItems = 10_000;
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    public Task InitializeAsync(CancellationToken cancellationToken = default) =>
        repository.InitializeAsync(cancellationToken);

    public async Task<IReadOnlyList<PlaylistModel>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var playlists = await repository.GetAllAsync(cancellationToken).ConfigureAwait(false);
        return await HydrateAsync(playlists, cancellationToken).ConfigureAwait(false);
    }

    public async Task<PlaylistModel?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var playlist = await repository.GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
        if (playlist is null)
        {
            return null;
        }

        var media = await GetMediaByIdAsync(cancellationToken).ConfigureAwait(false);
        return Hydrate(playlist, media);
    }

    public async Task<PlaylistModel> CreateAsync(string name, CancellationToken cancellationToken = default)
    {
        var normalizedName = ValidateName(name);
        var now = DateTimeOffset.UtcNow;
        var playlist = new PlaylistModel(Guid.NewGuid(), normalizedName, now, now, false, 1, []);
        await repository.SaveAsync(playlist, cancellationToken).ConfigureAwait(false);
        return playlist;
    }

    public async Task<PlaylistModel> RenameAsync(Guid id, string name, CancellationToken cancellationToken = default)
    {
        var playlist = await RequirePlaylistAsync(id, cancellationToken).ConfigureAwait(false);
        var renamed = playlist with { Name = ValidateName(name), UpdatedAtUtc = DateTimeOffset.UtcNow };
        await repository.SaveAsync(renamed, cancellationToken).ConfigureAwait(false);
        return renamed;
    }

    public async Task<PlaylistModel> DuplicateAsync(
        Guid id,
        string? name = null,
        CancellationToken cancellationToken = default)
    {
        var source = await RequirePlaylistAsync(id, cancellationToken).ConfigureAwait(false);
        var now = DateTimeOffset.UtcNow;
        var duplicate = source with
        {
            Id = Guid.NewGuid(),
            Name = ValidateName(string.IsNullOrWhiteSpace(name) ? $"{source.Name} Copy" : name),
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
            Items = source.Items.Select((item, index) => item with { Id = Guid.NewGuid(), Position = index }).ToArray()
        };
        await repository.SaveAsync(duplicate, cancellationToken).ConfigureAwait(false);
        return duplicate;
    }

    public Task DeleteAsync(Guid id, CancellationToken cancellationToken = default) =>
        repository.DeleteAsync(id, cancellationToken);

    public async Task<PlaylistModel> AddMediaAsync(
        Guid playlistId,
        IReadOnlyCollection<Guid> mediaIds,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(mediaIds);
        if (mediaIds.Count == 0)
        {
            throw new PlaylistValidationException("Select at least one media item to add.");
        }

        var playlist = await RequirePlaylistAsync(playlistId, cancellationToken).ConfigureAwait(false);
        if (playlist.Items.Count + mediaIds.Count > MaximumPlaylistItems)
        {
            throw new PlaylistValidationException($"A playlist cannot contain more than {MaximumPlaylistItems} entries.");
        }

        var media = await mediaRepository.GetAsync(
            new MediaFilter(IncludeMissing: true),
            cancellationToken).ConfigureAwait(false);
        var mediaById = media.ToDictionary(item => item.Id);
        var additions = new List<PlaylistItem>(mediaIds.Count);
        var position = playlist.Items.Count;
        foreach (var mediaId in mediaIds)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!mediaById.TryGetValue(mediaId, out var item))
            {
                throw new PlaylistValidationException($"Media entry {mediaId} is no longer available in the media library.");
            }

            additions.Add(CreatePlaylistItem(item, position++));
        }

        var updated = playlist with
        {
            UpdatedAtUtc = DateTimeOffset.UtcNow,
            Items = playlist.Items.Concat(additions).ToArray()
        };
        await repository.SaveAsync(updated, cancellationToken).ConfigureAwait(false);
        return updated;
    }

    public async Task<PlaylistModel> RemoveItemAsync(
        Guid playlistId,
        Guid itemId,
        CancellationToken cancellationToken = default)
    {
        var playlist = await RequirePlaylistAsync(playlistId, cancellationToken).ConfigureAwait(false);
        if (!playlist.Items.Any(item => item.Id == itemId))
        {
            throw new PlaylistValidationException($"Playlist item {itemId} was not found.");
        }

        var updated = playlist with
        {
            UpdatedAtUtc = DateTimeOffset.UtcNow,
            Items = playlist.Items
                .Where(item => item.Id != itemId)
                .OrderBy(item => item.Position)
                .Select((item, index) => item with { Position = index })
                .ToArray()
        };
        await repository.SaveAsync(updated, cancellationToken).ConfigureAwait(false);
        return updated;
    }

    public async Task<PlaylistModel> MoveItemAsync(
        Guid playlistId,
        Guid itemId,
        int newPosition,
        CancellationToken cancellationToken = default)
    {
        var playlist = await RequirePlaylistAsync(playlistId, cancellationToken).ConfigureAwait(false);
        var ordered = playlist.Items.OrderBy(item => item.Position).ToList();
        var currentPosition = ordered.FindIndex(item => item.Id == itemId);
        if (currentPosition < 0)
        {
            throw new PlaylistValidationException($"Playlist item {itemId} was not found.");
        }

        if (newPosition < 0 || newPosition >= ordered.Count)
        {
            throw new PlaylistValidationException($"Playlist position must be between 1 and {ordered.Count}.");
        }

        var movedItem = ordered[currentPosition];
        ordered.RemoveAt(currentPosition);
        ordered.Insert(newPosition, movedItem);
        var updated = playlist with
        {
            UpdatedAtUtc = DateTimeOffset.UtcNow,
            Items = ordered.Select((item, index) => item with { Position = index }).ToArray()
        };
        await repository.SaveAsync(updated, cancellationToken).ConfigureAwait(false);
        return updated;
    }

    public async Task<PlaylistModel> UpdateSettingsAsync(
        Guid playlistId,
        bool isLooping,
        int? repeatCount,
        CancellationToken cancellationToken = default)
    {
        if (repeatCount is < 1 or > 1000)
        {
            throw new PlaylistValidationException("Repeat count must be between 1 and 1000, or blank for unlimited.");
        }

        if (!isLooping && repeatCount is not null and not 1)
        {
            throw new PlaylistValidationException("A repeat count greater than one requires playlist looping.");
        }

        var playlist = await RequirePlaylistAsync(playlistId, cancellationToken).ConfigureAwait(false);
        var updated = playlist with
        {
            IsLooping = isLooping,
            RepeatCount = isLooping ? repeatCount : 1,
            UpdatedAtUtc = DateTimeOffset.UtcNow
        };
        await repository.SaveAsync(updated, cancellationToken).ConfigureAwait(false);
        return updated;
    }

    public async Task<PlaylistModel> UpdateItemSettingsAsync(
        Guid playlistId,
        Guid itemId,
        TimeSpan? durationOverride,
        PlaylistTransition transition,
        TimeSpan transitionDuration,
        CancellationToken cancellationToken = default)
    {
        if (durationOverride is { } duration && (duration <= TimeSpan.Zero || duration > TimeSpan.FromHours(24)))
        {
            throw new PlaylistValidationException("An item duration must be greater than zero and no more than 24 hours.");
        }

        if (!Enum.IsDefined(transition))
        {
            throw new PlaylistValidationException("Select a supported item transition.");
        }

        if (transitionDuration < TimeSpan.Zero || transitionDuration > TimeSpan.FromSeconds(30))
        {
            throw new PlaylistValidationException("Transition duration must be between 0 and 30 seconds.");
        }

        if (transition == PlaylistTransition.Cut && transitionDuration != TimeSpan.Zero)
        {
            throw new PlaylistValidationException("A cut transition cannot have a duration.");
        }

        if (transition == PlaylistTransition.Fade && transitionDuration <= TimeSpan.Zero)
        {
            throw new PlaylistValidationException("A fade transition must have a duration greater than zero.");
        }

        var playlist = await RequirePlaylistAsync(playlistId, cancellationToken).ConfigureAwait(false);
        var itemIndex = playlist.Items.ToList().FindIndex(item => item.Id == itemId);
        if (itemIndex < 0)
        {
            throw new PlaylistValidationException($"Playlist item {itemId} was not found.");
        }

        var items = playlist.Items.ToArray();
        var effectiveDuration = durationOverride ?? items[itemIndex].SourceDuration;
        if (transition == PlaylistTransition.Fade &&
            effectiveDuration is { } itemDuration &&
            transitionDuration > itemDuration)
        {
            throw new PlaylistValidationException("Fade duration cannot exceed the item duration.");
        }

        items[itemIndex] = items[itemIndex] with
        {
            DurationOverride = durationOverride,
            Transition = transition,
            TransitionDuration = transitionDuration
        };
        var updated = playlist with { Items = items, UpdatedAtUtc = DateTimeOffset.UtcNow };
        await repository.SaveAsync(updated, cancellationToken).ConfigureAwait(false);
        return updated;
    }

    public async Task ExportAsync(
        Guid playlistId,
        string filePath,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            throw new ArgumentException("An export file path is required.", nameof(filePath));
        }

        var playlist = await RequirePlaylistAsync(playlistId, cancellationToken).ConfigureAwait(false);
        var document = new PlaylistTransferDocument(
            CurrentSchemaVersion,
            playlist.Id,
            playlist.Name,
            playlist.IsLooping,
            playlist.RepeatCount,
            playlist.Items.OrderBy(item => item.Position)
                .Select(item => new PlaylistTransferItem(
                    item.MediaId,
                    item.DisplayNameSnapshot,
                    item.FilePathSnapshot,
                    (int)item.KindSnapshot,
                    item.Format,
                    item.FileSizeBytes,
                    item.SourceDuration?.Ticks,
                    item.Width,
                    item.Height,
                    item.FrameRate,
                    item.ThumbnailPath,
                    item.DurationOverride?.Ticks,
                    (int)item.Transition,
                    item.TransitionDuration.Ticks))
                .ToArray());
        var outputPath = Path.GetFullPath(filePath);
        var outputDirectory = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrEmpty(outputDirectory))
        {
            Directory.CreateDirectory(outputDirectory);
        }

        var temporaryPath = $"{outputPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            await using (var stream = new FileStream(
                             temporaryPath,
                             FileMode.CreateNew,
                             FileAccess.Write,
                             FileShare.None,
                             4096,
                             FileOptions.Asynchronous | FileOptions.WriteThrough))
            {
                await JsonSerializer.SerializeAsync(stream, document, JsonOptions, cancellationToken)
                    .ConfigureAwait(false);
                await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
            }

            File.Move(temporaryPath, outputPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }

    public async Task<PlaylistImportResult> ImportAsync(
        string filePath,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            throw new ArgumentException("An import file path is required.", nameof(filePath));
        }

        var fullPath = Path.GetFullPath(filePath);
        var fileInfo = new FileInfo(fullPath);
        if (!fileInfo.Exists)
        {
            throw new FileNotFoundException("The selected playlist file does not exist.", fullPath);
        }

        if (fileInfo.Length > MaximumImportSizeBytes)
        {
            throw new PlaylistImportException("Playlist import files cannot exceed 64 MB.");
        }

        PlaylistTransferDocument? document;
        try
        {
            await using var stream = new FileStream(
                fullPath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                4096,
                FileOptions.Asynchronous | FileOptions.SequentialScan);
            document = await JsonSerializer.DeserializeAsync<PlaylistTransferDocument>(
                    stream,
                    JsonOptions,
                    cancellationToken)
                .ConfigureAwait(false);
        }
        catch (JsonException exception)
        {
            throw new PlaylistImportException($"Playlist file is invalid: {exception.Message}");
        }

        ValidateTransferDocument(document);
        var mediaItems = await mediaRepository.GetAsync(
            new MediaFilter(IncludeMissing: true),
            cancellationToken).ConfigureAwait(false);
        var byId = mediaItems.ToDictionary(item => item.Id);
        var byPath = mediaItems.ToDictionary(item => NormalizePath(item.FilePath), PathComparer);
        var warnings = new List<string>();
        var now = DateTimeOffset.UtcNow;
        var importedItems = new List<PlaylistItem>(document!.Items.Count);

        for (var index = 0; index < document.Items.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var source = document.Items[index];
            var resolved = byId.GetValueOrDefault(source.MediaId);
            if (resolved is null && byPath.TryGetValue(NormalizePath(source.FilePath), out var pathMatch))
            {
                resolved = pathMatch;
            }

            var savedPath = resolved?.FilePath ?? source.FilePath;
            var isMissing = resolved?.IsMissing ?? !File.Exists(savedPath);
            if (resolved is null || isMissing)
            {
                warnings.Add($"Playlist item {index + 1} “{source.DisplayName}” is missing from the media library or its source file is unavailable: {savedPath}");
            }

            importedItems.Add(new PlaylistItem(
                Guid.NewGuid(),
                resolved?.Id ?? source.MediaId,
                index,
                resolved?.DisplayName ?? source.DisplayName,
                savedPath,
                resolved?.Kind ?? (MediaKind)source.MediaKind,
                resolved?.Duration ?? (source.SourceDurationTicks is { } ticks ? TimeSpan.FromTicks(ticks) : null),
                resolved?.FileSizeBytes ?? source.FileSizeBytes,
                resolved?.Width ?? source.Width,
                resolved?.Height ?? source.Height,
                resolved?.FrameRate ?? source.FrameRate,
                resolved?.Format ?? source.Format,
                resolved?.ThumbnailPath ?? source.ThumbnailPath,
                source.DurationOverrideTicks is { } overrideTicks ? TimeSpan.FromTicks(overrideTicks) : null,
                (PlaylistTransition)source.Transition,
                TimeSpan.FromTicks(source.TransitionDurationTicks),
                isMissing));
        }

        var playlist = new PlaylistModel(
            Guid.NewGuid(),
            ValidateName(document.Name),
            now,
            now,
            document.IsLooping,
            document.IsLooping ? document.RepeatCount : 1,
            importedItems);
        await repository.SaveAsync(playlist, cancellationToken).ConfigureAwait(false);
        return new PlaylistImportResult(playlist, warnings);
    }

    private async Task<PlaylistModel> RequirePlaylistAsync(Guid id, CancellationToken cancellationToken)
    {
        var playlist = await GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
        return playlist ?? throw new PlaylistValidationException($"Playlist {id} was not found.");
    }

    private async Task<IReadOnlyList<PlaylistModel>> HydrateAsync(
        IReadOnlyList<PlaylistModel> playlists,
        CancellationToken cancellationToken)
    {
        var media = await GetMediaByIdAsync(cancellationToken).ConfigureAwait(false);
        return playlists.Select(playlist => Hydrate(playlist, media)).ToArray();
    }

    private async Task<Dictionary<Guid, MediaItem>> GetMediaByIdAsync(CancellationToken cancellationToken)
    {
        var items = await mediaRepository.GetAsync(
            new MediaFilter(IncludeMissing: true),
            cancellationToken).ConfigureAwait(false);
        return items.ToDictionary(item => item.Id);
    }

    private static PlaylistModel Hydrate(PlaylistModel playlist, IReadOnlyDictionary<Guid, MediaItem> media)
    {
        var items = playlist.Items.Select(item =>
        {
            if (!media.TryGetValue(item.MediaId, out var current))
            {
                return item with { IsMissing = true };
            }

            return item with
            {
                DisplayNameSnapshot = current.DisplayName,
                FilePathSnapshot = current.FilePath,
                KindSnapshot = current.Kind,
                SourceDuration = current.Duration,
                FileSizeBytes = current.FileSizeBytes,
                Width = current.Width,
                Height = current.Height,
                FrameRate = current.FrameRate,
                Format = current.Format,
                ThumbnailPath = current.ThumbnailPath,
                IsMissing = current.IsMissing || !File.Exists(current.FilePath)
            };
        }).ToArray();
        return playlist with { Items = items };
    }

    private static PlaylistItem CreatePlaylistItem(MediaItem mediaItem, int position) =>
        new(
            Guid.NewGuid(),
            mediaItem.Id,
            position,
            mediaItem.DisplayName,
            mediaItem.FilePath,
            mediaItem.Kind,
            mediaItem.Duration,
            mediaItem.FileSizeBytes,
            mediaItem.Width,
            mediaItem.Height,
            mediaItem.FrameRate,
            mediaItem.Format,
            mediaItem.ThumbnailPath,
            null,
            PlaylistTransition.Cut,
            TimeSpan.Zero,
            mediaItem.IsMissing || !File.Exists(mediaItem.FilePath));

    private static void ValidateTransferDocument(PlaylistTransferDocument? document)
    {
        if (document is null)
        {
            throw new PlaylistImportException("Playlist import file is empty.");
        }

        if (document.SchemaVersion != CurrentSchemaVersion)
        {
            throw new PlaylistImportException(
                $"Playlist schema version {document.SchemaVersion} is not supported. Expected version {CurrentSchemaVersion}.");
        }

        try
        {
            _ = ValidateName(document.Name);
        }
        catch (PlaylistValidationException exception)
        {
            throw new PlaylistImportException(exception.Message);
        }

        if (document.Items is null || document.Items.Count > MaximumPlaylistItems)
        {
            throw new PlaylistImportException($"A playlist may contain no more than {MaximumPlaylistItems} items.");
        }

        if (document.RepeatCount is < 1 or > 1000 ||
            (!document.IsLooping && document.RepeatCount is not null and not 1))
        {
            throw new PlaylistImportException("Playlist repeat settings are invalid.");
        }

        foreach (var item in document.Items)
        {
            if (item is null)
            {
                throw new PlaylistImportException("Playlist contains an empty media reference.");
            }

            if (!IsValidTransferPath(item.FilePath) ||
                item.MediaId == Guid.Empty ||
                string.IsNullOrWhiteSpace(item.DisplayName) ||
                item.DisplayName.Length > 200 ||
                string.IsNullOrWhiteSpace(item.Format) ||
                item.Format.Length > 32 ||
                !Enum.IsDefined((MediaKind)item.MediaKind) ||
                !Enum.IsDefined((PlaylistTransition)item.Transition) ||
                item.FileSizeBytes < 0 ||
                item.SourceDurationTicks is < 0 ||
                item.DurationOverrideTicks is <= 0 or > TimeSpan.TicksPerDay ||
                item.Width is <= 0 ||
                item.Height is <= 0 ||
                item.FrameRate is { } frameRate && (!double.IsFinite(frameRate) || frameRate <= 0) ||
                item.TransitionDurationTicks < 0 ||
                item.TransitionDurationTicks > TimeSpan.FromSeconds(30).Ticks ||
                (PlaylistTransition)item.Transition == PlaylistTransition.Cut && item.TransitionDurationTicks != 0 ||
                (PlaylistTransition)item.Transition == PlaylistTransition.Fade &&
                (item.TransitionDurationTicks == 0 ||
                 (item.DurationOverrideTicks ?? item.SourceDurationTicks) is { } effectiveTicks &&
                 item.TransitionDurationTicks > effectiveTicks))
            {
                throw new PlaylistImportException("Playlist contains an invalid media reference or playback setting.");
            }
        }
    }

    private static bool IsValidTransferPath(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !Path.IsPathFullyQualified(filePath))
        {
            return false;
        }

        try
        {
            _ = Path.GetFullPath(filePath);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (NotSupportedException)
        {
            return false;
        }
        catch (PathTooLongException)
        {
            return false;
        }
    }

    private static string ValidateName(string name)
    {
        var normalized = name?.Trim();
        if (string.IsNullOrWhiteSpace(normalized))
        {
            throw new PlaylistValidationException("A playlist name cannot be empty.");
        }

        if (normalized.Length > 120 ||
            normalized.Any(character =>
                char.IsControl(character) ||
                character is '<' or '>' or ':' or '"' or '/' or '\\' or '|' or '?' or '*'))
        {
            throw new PlaylistValidationException("A playlist name must be 1–120 characters and cannot contain invalid file-name characters.");
        }

        return normalized;
    }

    private static readonly StringComparer PathComparer = OperatingSystem.IsWindows()
        ? StringComparer.OrdinalIgnoreCase
        : StringComparer.Ordinal;

    private static string NormalizePath(string path) => Path.GetFullPath(path);
}
