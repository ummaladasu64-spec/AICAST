using System.Globalization;

namespace AICAST.Media.Models;

public sealed record MediaItem(
    Guid Id,
    string FilePath,
    string DisplayName,
    MediaKind Kind,
    string Format,
    long FileSizeBytes,
    TimeSpan? Duration,
    int? Width,
    int? Height,
    double? FrameRate,
    string? Category,
    DateTimeOffset ImportedAtUtc,
    bool IsMissing,
    string? MetadataWarning,
    string? ThumbnailPath)
{
    public string DurationDisplay => Duration is { } duration
        ? duration.ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture)
        : "—";

    public string ResolutionDisplay => Width is { } width && Height is { } height
        ? $"{width} × {height}"
        : "—";

    public string FrameRateDisplay => FrameRate is { } frameRate
        ? $"{frameRate:0.##} fps"
        : "—";

    public string FileSizeDisplay => FileSizeBytes switch
    {
        >= 1_073_741_824 => $"{FileSizeBytes / 1_073_741_824d:0.##} GB",
        >= 1_048_576 => $"{FileSizeBytes / 1_048_576d:0.##} MB",
        >= 1024 => $"{FileSizeBytes / 1024d:0.##} KB",
        _ => $"{FileSizeBytes} B"
    };

    public string AvailabilityDisplay => IsMissing
        ? "MISSING"
        : MetadataWarning is not null
            ? "CHECK METADATA"
            : "AVAILABLE";
}
