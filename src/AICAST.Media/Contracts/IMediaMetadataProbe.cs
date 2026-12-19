using AICAST.Media.Models;

namespace AICAST.Media.Contracts;

public interface IMediaMetadataProbe
{
    Task<MediaMetadata> ReadAsync(string filePath, MediaKind kind, CancellationToken cancellationToken = default);
}
