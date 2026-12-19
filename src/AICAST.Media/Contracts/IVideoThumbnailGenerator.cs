namespace AICAST.Media.Contracts;

public interface IVideoThumbnailGenerator
{
    Task<string?> CreateAsync(string filePath, CancellationToken cancellationToken = default);
}
