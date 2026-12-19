using AICAST.Playlist.Models;
using PlaylistModel = AICAST.Playlist.Models.Playlist;

namespace AICAST.Playlist.Contracts;

public interface IPlaylistRepository
{
    Task InitializeAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<PlaylistModel>> GetAllAsync(CancellationToken cancellationToken = default);

    Task<PlaylistModel?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task SaveAsync(PlaylistModel playlist, CancellationToken cancellationToken = default);

    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}
