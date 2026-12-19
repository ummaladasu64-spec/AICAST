namespace AICAST.Media.Models;

public sealed record MediaImportError(string FilePath, string Message);

public sealed record MediaImportResult(
    int ImportedCount,
    int SkippedCount,
    IReadOnlyList<MediaImportError> Errors);
