using AICAST.Playlist.Models;
using PlaylistModel = AICAST.Playlist.Models.Playlist;

namespace AICAST.Playlist.Contracts;

public interface IPlaylistService
{
    Task InitializeAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<PlaylistModel>> GetAllAsync(CancellationToken cancellationToken = default);

    Task<PlaylistModel?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task<PlaylistModel> CreateAsync(string name, CancellationToken cancellationToken = default);

    Task<PlaylistModel> RenameAsync(Guid id, string name, CancellationToken cancellationToken = default);

    Task<PlaylistModel> DuplicateAsync(Guid id, string? name = null, CancellationToken cancellationToken = default);

    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);

    Task<PlaylistModel> AddMediaAsync(Guid playlistId, IReadOnlyCollection<Guid> mediaIds, CancellationToken cancellationToken = default);

    Task<PlaylistModel> RemoveItemAsync(Guid playlistId, Guid itemId, CancellationToken cancellationToken = default);

    Task<PlaylistModel> MoveItemAsync(Guid playlistId, Guid itemId, int newPosition, CancellationToken cancellationToken = default);

    Task<PlaylistModel> UpdateSettingsAsync(
        Guid playlistId,
        bool isLooping,
        int? repeatCount,
        CancellationToken cancellationToken = default);

    Task<PlaylistModel> UpdateItemSettingsAsync(
        Guid playlistId,
        Guid itemId,
        TimeSpan? durationOverride,
        PlaylistTransition transition,
        TimeSpan transitionDuration,
        CancellationToken cancellationToken = default);

    Task ExportAsync(Guid playlistId, string filePath, CancellationToken cancellationToken = default);

    Task<PlaylistImportResult> ImportAsync(string filePath, CancellationToken cancellationToken = default);
}
