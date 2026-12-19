using AICAST.Media.Models;

namespace AICAST.Media;

public static class MediaFileTypes
{
    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png"
    };

    private static readonly HashSet<string> VideoExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".mov", ".avi", ".mkv"
    };

    public static bool TryGetKind(string filePath, out MediaKind kind)
    {
        var extension = Path.GetExtension(filePath);
        if (ImageExtensions.Contains(extension))
        {
            kind = MediaKind.Image;
            return true;
        }

        if (VideoExtensions.Contains(extension))
        {
            kind = MediaKind.Video;
            return true;
        }

        kind = default;
        return false;
    }

    public static IReadOnlyCollection<string> SupportedExtensions { get; } =
        ImageExtensions.Concat(VideoExtensions).Order(StringComparer.OrdinalIgnoreCase).ToArray();
}
