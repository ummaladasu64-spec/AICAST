namespace AICAST.Media.Models;

public sealed record MediaMetadata(
    string Format,
    TimeSpan? Duration,
    int? Width,
    int? Height,
    double? FrameRate,
    string? Warning);
