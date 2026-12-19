namespace AICAST.Media.Models;

public sealed record MediaFilter(
    string? SearchText = null,
    string? Category = null,
    MediaKind? Kind = null,
    bool IncludeMissing = true);
