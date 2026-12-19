using System.Text.Json.Serialization;

namespace AICAST.Playlist.Models;

public sealed record PlaylistTransferDocument(
    int SchemaVersion,
    Guid Id,
    string Name,
    bool IsLooping,
    int? RepeatCount,
    IReadOnlyList<PlaylistTransferItem> Items);

public sealed record PlaylistTransferItem(
    Guid MediaId,
    string DisplayName,
    string FilePath,
    int MediaKind,
    string Format,
    long FileSizeBytes,
    long? SourceDurationTicks,
    int? Width,
    int? Height,
    double? FrameRate,
    string? ThumbnailPath,
    long? DurationOverrideTicks,
    int Transition,
    long TransitionDurationTicks);
