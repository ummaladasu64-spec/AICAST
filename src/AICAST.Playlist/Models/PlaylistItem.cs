using AICAST.Media.Models;
using System.Globalization;

namespace AICAST.Playlist.Models;

public sealed record PlaylistItem(
    Guid Id,
    Guid MediaId,
    int Position,
    string DisplayNameSnapshot,
    string FilePathSnapshot,
    MediaKind KindSnapshot,
    TimeSpan? SourceDuration,
    long FileSizeBytes,
    int? Width,
    int? Height,
    double? FrameRate,
    string Format,
    string? ThumbnailPath,
    TimeSpan? DurationOverride,
    PlaylistTransition Transition,
    TimeSpan TransitionDuration,
    bool IsMissing)
{
    public TimeSpan? EffectiveDuration => DurationOverride ?? SourceDuration;

    public string PositionDisplay => (Position + 1).ToString("00", CultureInfo.InvariantCulture);

    public string EffectiveDurationDisplay => EffectiveDuration is { } duration
        ? $"{(long)duration.TotalHours:00}:{duration.Minutes:00}:{duration.Seconds:00}"
        : "Duration unknown";
}
